using RAG.Domain.ValueObjects;
using RAG.Ingestion;

namespace RAG.Ingestion.Tests;

public class TextChunkerTests
{
    [Fact]
    public void Chunk_texto_menor_que_o_limite_retorna_fragmento_unico()
    {
        var policy = ChunkingPolicy.Create(maxCharacters: 100, overlapCharacters: 10);

        var chunks = TextChunker.Chunk("texto curto", policy);

        Assert.Single(chunks);
        Assert.Equal("texto curto", chunks[0]);
    }

    [Fact]
    public void Chunk_texto_vazio_retorna_lista_vazia() =>
        Assert.Empty(TextChunker.Chunk(string.Empty, ChunkingPolicy.Default));

    [Fact]
    public void Chunk_respeita_limite_e_sobreposição()
    {
        var policy = ChunkingPolicy.Create(maxCharacters: 10, overlapCharacters: 4);
        var text = "abcdefghijklmno"; // 15 caracteres

        var chunks = TextChunker.Chunk(text, policy);

        // Passo = max - overlap = 6; 15 caracteres produzem 2 fragmentos.
        Assert.Equal(2, chunks.Count);
        Assert.All(chunks, chunk => Assert.True(chunk.Length <= 10));

        // O fragmento seguinte inicia com os últimos 4 caracteres do anterior.
        Assert.StartsWith(chunks[0][^4..], chunks[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Chunk_ignora_fragmentos_formados_apenas_por_espacos()
    {
        var policy = ChunkingPolicy.Create(maxCharacters: 5, overlapCharacters: 0);

        var chunks = TextChunker.Chunk("aaaa     bbbb", policy);

        Assert.All(chunks, chunk => Assert.False(string.IsNullOrWhiteSpace(chunk)));
    }

    [Fact]
    public void Chunk_e_deterministico_para_a_mesma_entrada()
    {
        var policy = ChunkingPolicy.Create(maxCharacters: 32, overlapCharacters: 8);
        var text = new string('x', 200);

        Assert.Equal(TextChunker.Chunk(text, policy), TextChunker.Chunk(text, policy));
    }
}
