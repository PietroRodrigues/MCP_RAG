using System.Text;
using Microsoft.Data.Sqlite;
using RAG.Domain.Contracts;
using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;

namespace RAG.Infrastructure.Persistence;

/// <summary>
/// Recuperação híbrida (ADR-0008): recall lexical via FTS5, recall semântico por cosseno sobre os
/// vetores persistidos, fusão por Reciprocal Rank Fusion e ranking ponderado por atualidade e confiança.
/// O escopo é sempre aplicado e o número de resultados é limitado por teto rígido.
/// </summary>
public sealed class SqliteRetrievalStore : IRetrievalStore
{
    private const int ReciprocalRankK = 60;
    private const int RecallDepth = 50;
    private const int DefaultMaxResults = 10;
    private const double RecencyWeight = 0.2;
    private const double ConfidenceWeight = 0.2;

    private const string MemoryColumns =
        "m.memory_id, m.category, m.content, m.scope, m.status, m.confidence, m.provenance, m.updated_at";

    private readonly SqliteDatabase _database;
    private readonly IEmbeddingProvider _embeddingProvider;
    private readonly IClock _clock;
    private readonly int _maxResultsCeiling;
    private readonly double _recencyHalfLifeDays;

    public SqliteRetrievalStore(
        SqliteDatabase database,
        IEmbeddingProvider embeddingProvider,
        IClock clock,
        int maxResultsCeiling = 50,
        double recencyHalfLifeDays = 30)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _embeddingProvider = embeddingProvider ?? throw new ArgumentNullException(nameof(embeddingProvider));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));

        if (maxResultsCeiling <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxResultsCeiling), "Teto de resultados deve ser positivo.");
        }

        if (recencyHalfLifeDays <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(recencyHalfLifeDays), "Meia-vida de atualidade deve ser positiva.");
        }

        _maxResultsCeiling = maxResultsCeiling;
        _recencyHalfLifeDays = recencyHalfLifeDays;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RetrievedChunk>> SearchChunksAsync(RetrievalQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var tokens = QueryTokenizer.Tokenize(query.Text);
        var limit = ResolveLimit(query.MaxResults);

        var lexical = tokens.Count == 0
            ? []
            : await SearchChunksLexicalAsync(query.Scope, tokens, limit, cancellationToken);

        var semantic = await SearchChunksSemanticAsync(query, cancellationToken);

        return Fuse(
            lexical,
            semantic,
            chunk => chunk.ChunkId,
            chunk => chunk.UpdatedAt,
            _ => 1d,
            (chunk, score) => chunk with { Score = score },
            limit);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RetrievedMemory>> SearchMemoriesAsync(RetrievalQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var tokens = QueryTokenizer.Tokenize(query.Text);
        var limit = ResolveLimit(query.MaxResults);

        var lexical = tokens.Count == 0
            ? []
            : await SearchMemoriesLexicalAsync(query, tokens, limit, cancellationToken);

        var semantic = await SearchMemoriesSemanticAsync(query, cancellationToken);

        return Fuse(
            lexical,
            semantic,
            memory => memory.MemoryId,
            memory => memory.UpdatedAt,
            memory => 1d + (ConfidenceWeight * memory.Confidence),
            (memory, score) => memory with { Score = score },
            limit);
    }

    private async Task<IReadOnlyList<RetrievedChunk>> SearchChunksLexicalAsync(
        ProjectScope scope,
        IReadOnlyList<string> tokens,
        int limit,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT c.chunk_id, c.document_id, d.path, c.text, c.updated_at
            FROM chunks_fts
            INNER JOIN chunks c ON c.row_id = chunks_fts.rowid
            INNER JOIN documents d ON d.document_id = c.document_id
            INNER JOIN sources s ON s.source_id = d.source_id
            WHERE chunks_fts MATCH $match AND s.scope = $scope AND s.is_authorized = 1 AND d.status = $indexed
            ORDER BY bm25(chunks_fts)
            LIMIT $limit;
            """;

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = sql;
        command.Parameters.AddWithValue("$match", BuildMatchExpression(tokens));
        command.Parameters.AddWithValue("$scope", scope.Name);
        command.Parameters.AddWithValue("$indexed", (int)DocumentStatus.Indexed);
        command.Parameters.AddWithValue("$limit", limit);

        var results = new List<RetrievedChunk>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(new RetrievedChunk(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                reader.GetString(2),
                reader.GetString(3),
                Score: 0d,
                ParseTimestamp(reader.GetString(4))));
        }

        return results;
    }

    private async Task<IReadOnlyList<RetrievedChunk>> SearchChunksSemanticAsync(RetrievalQuery query, CancellationToken cancellationToken)
    {
        var embedding = await _embeddingProvider.EmbedAsync(query.Text, cancellationToken);

        if (embedding.IsEmpty)
        {
            return [];
        }

        const string sql = """
            SELECT c.chunk_id, c.document_id, d.path, c.text, c.embedding, c.updated_at
            FROM chunks c
            INNER JOIN documents d ON d.document_id = c.document_id
            INNER JOIN sources s ON s.source_id = d.source_id
            WHERE s.scope = $scope AND c.embedding IS NOT NULL AND s.is_authorized = 1 AND d.status = $indexed
            ORDER BY c.updated_at DESC;
            """;

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = sql;
        command.Parameters.AddWithValue("$scope", query.Scope.Name);
        command.Parameters.AddWithValue("$indexed", (int)DocumentStatus.Indexed);

        var candidates = new List<(RetrievedChunk Chunk, double Similarity)>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var stored = reader.IsDBNull(4) ? ReadOnlyMemory<float>.Empty : EmbeddingBlob.FromBlob((byte[])reader.GetValue(4));

            if (stored.IsEmpty)
            {
                continue;
            }

            var similarity = CosineSimilarity(embedding, stored);

            if (similarity <= 0d)
            {
                continue;
            }

            candidates.Add((
                new RetrievedChunk(
                    Guid.Parse(reader.GetString(0)),
                    Guid.Parse(reader.GetString(1)),
                    reader.GetString(2),
                    reader.GetString(3),
                    Score: similarity,
                    ParseTimestamp(reader.GetString(5))),
                similarity));
        }

        return candidates
            .OrderByDescending(candidate => candidate.Similarity)
            .Take(RecallDepth)
            .Select(candidate => candidate.Chunk)
            .ToList();
    }

    private async Task<IReadOnlyList<RetrievedMemory>> SearchMemoriesLexicalAsync(
        RetrievalQuery query,
        IReadOnlyList<string> tokens,
        int limit,
        CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = BuildMemorySql(query, lexical: true);
        command.Parameters.AddWithValue("$match", BuildMatchExpression(tokens));
        AddMemoryFilterParameters(command, query);
        command.Parameters.AddWithValue("$limit", limit);

        var results = new List<RetrievedMemory>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(ReadMemory(reader));
        }

        return results;
    }

    private async Task<IReadOnlyList<RetrievedMemory>> SearchMemoriesSemanticAsync(RetrievalQuery query, CancellationToken cancellationToken)
    {
        var embedding = await _embeddingProvider.EmbedAsync(query.Text, cancellationToken);

        if (embedding.IsEmpty)
        {
            return [];
        }

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = BuildMemorySql(query, lexical: false);
        AddMemoryFilterParameters(command, query);

        var candidates = new List<(RetrievedMemory Memory, double Similarity)>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var memory = ReadMemory(reader);
            var stored = reader.IsDBNull(8) ? ReadOnlyMemory<float>.Empty : EmbeddingBlob.FromBlob((byte[])reader.GetValue(8));

            if (stored.IsEmpty)
            {
                continue;
            }

            var similarity = CosineSimilarity(embedding, stored);

            if (similarity <= 0d)
            {
                continue;
            }

            candidates.Add((memory, similarity));
        }

        return candidates
            .OrderByDescending(candidate => candidate.Similarity)
            .Take(RecallDepth)
            .Select(candidate => candidate.Memory)
            .ToList();
    }

    private static string BuildMemorySql(RetrievalQuery query, bool lexical)
    {
        var conditions = new List<string> { "m.scope = $scope" };

        conditions.Add(query.Status is not null ? "m.status = $status" : "m.status <> $discarded");

        if (query.Category is not null)
        {
            conditions.Add("m.category = $category");
        }

        if (query.MinConfidence > 0d)
        {
            conditions.Add("m.confidence >= $minConfidence");
        }

        var sql = new StringBuilder();

        if (lexical)
        {
            sql.Append("SELECT ").Append(MemoryColumns).AppendLine();
            sql.AppendLine("FROM memories_fts");
            sql.AppendLine("INNER JOIN memories m ON m.rowid = memories_fts.rowid");
            sql.Append("WHERE memories_fts MATCH $match AND ").Append(string.Join(" AND ", conditions)).AppendLine();
            sql.AppendLine("ORDER BY bm25(memories_fts)");
            sql.Append("LIMIT $limit;");

            return sql.ToString();
        }

        sql.Append("SELECT ").Append(MemoryColumns).Append(", m.embedding").AppendLine();
        sql.AppendLine("FROM memories m");
        sql.Append("WHERE ").Append(string.Join(" AND ", conditions)).AppendLine();
        sql.AppendLine("ORDER BY m.updated_at DESC;");

        return sql.ToString();
    }

    private static void AddMemoryFilterParameters(SqliteCommand command, RetrievalQuery query)
    {
        command.Parameters.AddWithValue("$scope", query.Scope.Name);

        if (query.Status is { } status)
        {
            command.Parameters.AddWithValue("$status", (int)status);
        }
        else
        {
            command.Parameters.AddWithValue("$discarded", (int)MemoryStatus.Discarded);
        }

        if (query.Category is { } category)
        {
            command.Parameters.AddWithValue("$category", (int)category);
        }

        if (query.MinConfidence > 0d)
        {
            command.Parameters.AddWithValue("$minConfidence", query.MinConfidence);
        }
    }

    private static string BuildMatchExpression(IReadOnlyList<string> tokens) =>
        string.Join(" OR ", tokens.Select(token => $"\"{token}\""));

    private List<T> Fuse<T>(
        IReadOnlyList<T> lexical,
        IReadOnlyList<T> semantic,
        Func<T, object> identity,
        Func<T, DateTimeOffset> updatedAt,
        Func<T, double> weight,
        Func<T, double, T> withScore,
        int limit)
        where T : notnull
    {
        // Chave de fusão = identidade estável (ID); o score do record NÃO participa da chave,
        // evitando duplicação do mesmo item quando os rankings lexical/semântico atribuem scores distintos.
        var fused = new Dictionary<object, (T Item, double Score, DateTimeOffset UpdatedAt)>();

        foreach (var ranking in new[] { lexical, semantic })
        {
            for (var index = 0; index < ranking.Count; index++)
            {
                var item = ranking[index];
                var key = identity(item);
                var contribution = 1d / (ReciprocalRankK + index + 1);

                if (fused.TryGetValue(key, out var current))
                {
                    fused[key] = (current.Item, current.Score + contribution, current.UpdatedAt);
                }
                else
                {
                    fused[key] = (item, contribution, updatedAt(item));
                }
            }
        }

        return fused
            .Select(entry => (Item: entry.Value.Item, Score: entry.Value.Score * RecencyFactor(entry.Value.UpdatedAt) * weight(entry.Value.Item)))
            .OrderByDescending(candidate => candidate.Score)
            .Take(limit)
            .Select(candidate => withScore(candidate.Item, candidate.Score))
            .ToList();
    }

    private double RecencyFactor(DateTimeOffset updatedAt)
    {
        var ageInDays = Math.Max(0d, (_clock.UtcNow - updatedAt).TotalDays);
        var decay = 1d / (1d + ageInDays / _recencyHalfLifeDays);

        return 1d + (RecencyWeight * decay);
    }

    private int ResolveLimit(int requested) =>
        Math.Clamp(requested <= 0 ? DefaultMaxResults : requested, 1, _maxResultsCeiling);

    private static double CosineSimilarity(ReadOnlyMemory<float> left, ReadOnlyMemory<float> right)
    {
        if (left.Length != right.Length || left.IsEmpty)
        {
            return 0d;
        }

        var dot = 0d;
        var leftNorm = 0d;
        var rightNorm = 0d;

        for (var index = 0; index < left.Length; index++)
        {
            dot += (double)left.Span[index] * right.Span[index];
            leftNorm += (double)left.Span[index] * left.Span[index];
            rightNorm += (double)right.Span[index] * right.Span[index];
        }

        if (leftNorm <= 0d || rightNorm <= 0d)
        {
            return 0d;
        }

        return dot / (Math.Sqrt(leftNorm) * Math.Sqrt(rightNorm));
    }

    private static RetrievedMemory ReadMemory(SqliteDataReader reader) => new(
        Guid.Parse(reader.GetString(0)),
        (MemoryCategory)reader.GetInt32(1),
        reader.GetString(2),
        ProjectScope.Create(reader.GetString(3)),
        (MemoryStatus)reader.GetInt32(4),
        reader.GetDouble(5),
        (Provenance)reader.GetInt32(6),
        ParseTimestamp(reader.GetString(7)),
        Score: 0d);

    private static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.Parse(value, null, System.Globalization.DateTimeStyles.RoundtripKind);
}
