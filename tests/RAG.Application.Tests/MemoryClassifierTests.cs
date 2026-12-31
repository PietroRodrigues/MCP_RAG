using RAG.Domain.Enums;
using RAG.Memory;

namespace RAG.Application.Tests;

public class MemoryClassifierTests
{
    [Theory]
    [InlineData("Prefiro sempre revisar o código antes do merge", MemoryCategory.Procedural)]
    [InlineData("Decidimos migrar o banco para SQLite local", MemoryCategory.Episodic)]
    [InlineData("Estado atual do projeto e fase concluída", MemoryCategory.Contextual)]
    [InlineData("O SQLite armazena vetores em BLOB local", MemoryCategory.Semantic)]
    [InlineData("O repositório utiliza .NET 10 com SQLite", MemoryCategory.Contextual)]
    public void Classify_aplica_heuristicas_lexicas(string content, MemoryCategory expected) =>
        Assert.Equal(expected, MemoryClassifier.Classify(content));

    [Fact]
    public void Classify_respeita_rotulo_explicito() =>
        Assert.Equal(MemoryCategory.Contextual, MemoryClassifier.Classify("Prefiro sempre decidir", MemoryCategory.Contextual));

    [Fact]
    public void IsInferred_indica_quando_a_categoria_veio_de_heurística()
    {
        Assert.True(MemoryClassifier.IsInferred("texto qualquer", null));
        Assert.False(MemoryClassifier.IsInferred("texto qualquer", MemoryCategory.Semantic));
    }
}
