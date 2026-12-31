using RAG.Domain.Exceptions;
using RAG.Domain.ValueObjects;

namespace RAG.Domain.Entities;

/// <summary>
/// Fonte local de conhecimento explicitamente autorizada (seções 3 e 6 do ArquiteturaBase).
/// Somente fontes autorizadas e pertencentes ao escopo podem ser descobertas, lidas e indexadas.
/// </summary>
public sealed class Source
{
    private const int MaxRootPathLength = 1_024;

    private Source(
        Guid id,
        string rootPath,
        ProjectScope scope,
        bool isAuthorized,
        DateTimeOffset createdAt,
        DateTimeOffset? authorizedAt)
    {
        Id = id;
        RootPath = rootPath;
        Scope = scope;
        IsAuthorized = isAuthorized;
        CreatedAt = createdAt;
        AuthorizedAt = authorizedAt;
    }

    public Guid Id { get; }

    /// <summary>Caminho absoluto da raiz autorizada; base para a validação anti-traversal.</summary>
    public string RootPath { get; }

    /// <summary>Projeto ao qual a fonte pertence; aplicado como filtro em toda consulta.</summary>
    public ProjectScope Scope { get; }

    public bool IsAuthorized { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? AuthorizedAt { get; }

    /// <summary>Cria uma fonte ainda não autorizada a partir de um caminho absoluto e de um escopo.</summary>
    public static Source Create(Guid id, string rootPath, ProjectScope scope, DateTimeOffset utcNow)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleException("Fonte exige identificador.");
        }

        ArgumentNullException.ThrowIfNull(scope);
        ValidateRootPath(rootPath);

        return new Source(id, rootPath.Trim(), scope, isAuthorized: false, utcNow, null);
    }

    /// <summary>Reconstitui uma fonte persistida. Uso restrito à camada de persistência.</summary>
    public static Source Restore(
        Guid id,
        string rootPath,
        ProjectScope scope,
        bool isAuthorized,
        DateTimeOffset createdAt,
        DateTimeOffset? authorizedAt)
    {
        ValidateRootPath(rootPath);

        return new Source(id, rootPath, scope, isAuthorized, createdAt, authorizedAt);
    }

    /// <summary>Autoriza a leitura da fonte.</summary>
    public Source Authorize(DateTimeOffset utcNow) =>
        IsAuthorized
            ? this
            : new Source(Id, RootPath, Scope, isAuthorized: true, CreatedAt, utcNow);

    /// <summary>Revoga a autorização; a fonte deixa de ser elegível para ingestão.</summary>
    public Source Revoke() =>
        IsAuthorized
            ? new Source(Id, RootPath, Scope, isAuthorized: false, CreatedAt, AuthorizedAt)
            : this;

    private static void ValidateRootPath(string rootPath)
    {
        ArgumentNullException.ThrowIfNull(rootPath);

        var normalized = rootPath.Trim();

        if (normalized.Length == 0)
        {
            throw new DomainRuleException("Fonte exige caminho raiz.");
        }

        if (normalized.Length > MaxRootPathLength)
        {
            throw new DomainRuleException($"Caminho raiz da fonte excede {MaxRootPathLength} caracteres.");
        }

        if (!System.IO.Path.IsPathFullyQualified(normalized))
        {
            throw new DomainRuleException("Caminho raiz da fonte deve ser absoluto.");
        }
    }
}
