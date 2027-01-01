using RAG.Domain.Entities;
using RAG.Domain.ValueObjects;

namespace RAG.Domain.Contracts;

/// <summary>
/// Persistência das fontes locais autorizadas. Toda leitura aplica o filtro de escopo (seção 11 do ArquiteturaBase).
/// </summary>
public interface ISourceStore
{
    Task<Source?> FindAsync(Guid id, ProjectScope scope, CancellationToken cancellationToken = default);

    /// <summary>Lista fontes do escopo; por padrão apenas as autorizadas, elegíveis para ingestão.</summary>
    Task<IReadOnlyList<Source>> ListAsync(ProjectScope scope, bool onlyAuthorized = true, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lista os escopos que possuem ao menos uma fonte autorizada. Usado pelo processamento
    /// em background para percorrer todos os projetos elegíveis sem configuração duplicada.
    /// </summary>
    Task<IReadOnlyList<ProjectScope>> ListScopesAsync(CancellationToken cancellationToken = default);

    Task AddAsync(Source source, CancellationToken cancellationToken = default);

    Task UpdateAsync(Source source, CancellationToken cancellationToken = default);

    /// <summary>
    /// Remove a fonte do escopo (uso administrativo local). Documentos e fragmentos derivados
    /// ficam órfãos e permanecem ocultos pelos filtros da recuperação — sem deleção de dados.
    /// </summary>
    Task DeleteAsync(Guid id, ProjectScope scope, CancellationToken cancellationToken = default);
}
