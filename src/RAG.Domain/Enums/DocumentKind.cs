namespace RAG.Domain.Enums;

/// <summary>Tipo de documento detectado na ingestão (seção 6 do ArquiteturaBase).</summary>
public enum DocumentKind
{
    /// <summary>Texto não estruturado.</summary>
    PlainText = 0,

    /// <summary>Markdown ou documentação técnica.</summary>
    Markdown = 1,

    /// <summary>Arquivo de código-fonte.</summary>
    Code = 2,

    /// <summary>Tipo desconhecido ou não suportado; registrado, nunca ignorado silenciosamente.</summary>
    Unknown = 3,
}
