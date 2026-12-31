using RAG.Domain.ValueObjects;

namespace RAG.Domain.Contracts;

/// <summary>
/// Autorização de acesso por identidade (seção 11 do ArquiteturaBase): impede que um Harness
/// acesse memórias, documentos ou auditoria fora do escopo que lhe foi concedido.
/// </summary>
public interface IScopeAuthorizer
{
    /// <summary>Indica se a identidade pode operar sobre o escopo informado.</summary>
    Task<bool> IsAllowedAsync(string? identity, ProjectScope scope, CancellationToken cancellationToken = default);
}
