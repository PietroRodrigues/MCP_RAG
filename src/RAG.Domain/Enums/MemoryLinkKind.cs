namespace RAG.Domain.Enums;

/// <summary>Tipo de vínculo entre memórias, usado na consolidação e na detecção de conflitos.</summary>
public enum MemoryLinkKind
{
    /// <summary>As memórias descrevem o mesmo fato (duplicidade confirmada).</summary>
    Duplicate = 0,

    /// <summary>Memórias relacionadas por tema, projeto ou contexto.</summary>
    Related = 1,

    /// <summary>Memórias que entram em conflito e exigem revisão humana.</summary>
    Contradicts = 2,
}
