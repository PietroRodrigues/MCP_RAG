namespace RAG.Domain.Enums;

/// <summary>Categorias de memória definidas na seção 5 do ArquiteturaBase.</summary>
public enum MemoryCategory
{
    /// <summary>Informações relativamente estáveis: perfil técnico, preferências, fatos e tecnologias.</summary>
    Semantic = 0,

    /// <summary>Eventos relevantes: experiências, decisões, problemas solucionados.</summary>
    Episodic = 1,

    /// <summary>Como o usuário trabalha: processos, padrões e preferências de interação.</summary>
    Procedural = 2,

    /// <summary>Informações de um projeto específico: objetivos, arquitetura, estado e pendências.</summary>
    Contextual = 3,
}
