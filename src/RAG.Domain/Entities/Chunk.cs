using RAG.Domain.Exceptions;

namespace RAG.Domain.Entities;

/// <summary>
/// Fragmento indexável de um documento, com rastreabilidade até a fonte original (seções 6 e 7 do ArquiteturaBase).
/// </summary>
public sealed class Chunk
{
    private const int MaxTextLength = 20_000;

    private Chunk(
        Guid id,
        Guid documentId,
        int ordinal,
        string text,
        ReadOnlyMemory<float> embedding,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        DocumentId = documentId;
        Ordinal = ordinal;
        Text = text;
        Embedding = embedding;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; }

    public Guid DocumentId { get; }

    /// <summary>Posição do fragmento dentro do documento; inicia em 0.</summary>
    public int Ordinal { get; }

    public string Text { get; }

    /// <summary>Vetor de embeddings; vazio enquanto o fragmento ainda não foi vetorizado.</summary>
    public ReadOnlyMemory<float> Embedding { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; }

    public bool IsVectorized => !Embedding.IsEmpty;

    /// <summary>Cria um fragmento validado, ainda sem embeddings.</summary>
    public static Chunk Create(Guid id, Guid documentId, int ordinal, string text, DateTimeOffset utcNow)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleException("Fragmento exige identificador.");
        }

        if (documentId == Guid.Empty)
        {
            throw new DomainRuleException("Fragmento exige documento de origem.");
        }

        if (ordinal < 0)
        {
            throw new DomainRuleException("Ordinal do fragmento não pode ser negativo.");
        }

        ArgumentNullException.ThrowIfNull(text);

        if (string.IsNullOrWhiteSpace(text))
        {
            throw new DomainRuleException("Fragmento exige texto não vazio.");
        }

        if (text.Length > MaxTextLength)
        {
            throw new DomainRuleException($"Texto do fragmento excede {MaxTextLength} caracteres.");
        }

        return new Chunk(id, documentId, ordinal, text.Trim(), ReadOnlyMemory<float>.Empty, utcNow, utcNow);
    }

    /// <summary>Reconstitui um fragmento persistido. Uso restrito à camada de persistência.</summary>
    public static Chunk Restore(
        Guid id,
        Guid documentId,
        int ordinal,
        string text,
        ReadOnlyMemory<float> embedding,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt) =>
        new(id, documentId, ordinal, text, embedding, createdAt, updatedAt);

    /// <summary>Associa o vetor gerado pelo provedor de embeddings, preservando os demais dados.</summary>
    public Chunk WithEmbedding(ReadOnlyMemory<float> embedding, DateTimeOffset utcNow)
    {
        if (embedding.IsEmpty)
        {
            throw new DomainRuleException("Embedding não pode ser vazio.");
        }

        var values = embedding.Span;
        for (var index = 0; index < values.Length; index++)
        {
            if (float.IsNaN(values[index]) || float.IsInfinity(values[index]))
            {
                throw new DomainRuleException("Embedding contém valor inválido (NaN ou infinito).");
            }
        }

        return new Chunk(Id, DocumentId, Ordinal, Text, embedding, CreatedAt, utcNow);
    }
}
