namespace RAG.Domain.Contracts;

/// <summary>Abstração de geração de identificadores, permitindo testes reprodutíveis.</summary>
public interface IIdGenerator
{
    Guid NewId();
}
