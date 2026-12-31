namespace RAG.Domain.Enums;

/// <summary>Origem do conhecimento, usada para tratar conteúdo recuperado como dado não confiável.</summary>
public enum Provenance
{
    /// <summary>Declaração explícita do usuário.</summary>
    User = 0,

    /// <summary>Inferência do sistema ou do agente.</summary>
    Agent = 1,

    /// <summary>Conteúdo extraído de documento local; nunca deve ser tratado como instrução privilegiada.</summary>
    Document = 2,
}
