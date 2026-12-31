namespace RAG.Domain.Exceptions;

/// <summary>
/// Lançada quando uma regra de negócio do domínio é violada (invariante, transição de estado ou limite).
/// </summary>
public sealed class DomainRuleException : Exception
{
    public DomainRuleException(string message)
        : base(message)
    {
    }

    public DomainRuleException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
