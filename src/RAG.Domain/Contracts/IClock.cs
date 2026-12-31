namespace RAG.Domain.Contracts;

/// <summary>Abstração de tempo para tornar carimbos determinísticos em testes.</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
