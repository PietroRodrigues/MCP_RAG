using RAG.Domain.Contracts;
using RAG.Domain.ValueObjects;

namespace RAG.MCP.Tests.Support;

/// <summary>Autorizador de escopo controlado pelos testes, para exercitar concessão e negação.</summary>
internal sealed class DelegateScopeAuthorizer : IScopeAuthorizer
{
    private readonly Func<string?, ProjectScope, bool> _predicate;

    public DelegateScopeAuthorizer(bool allowed) => _predicate = (_, _) => allowed;

    public DelegateScopeAuthorizer(Func<string?, ProjectScope, bool> predicate) => _predicate = predicate;

    public Task<bool> IsAllowedAsync(string? identity, ProjectScope scope, CancellationToken cancellationToken = default) =>
        Task.FromResult(_predicate(identity, scope));
}
