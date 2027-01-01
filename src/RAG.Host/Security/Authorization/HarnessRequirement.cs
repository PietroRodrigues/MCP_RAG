using Microsoft.AspNetCore.Authorization;

namespace RAG.Host.Security.Authorization;

/// <summary>
/// Requisito de autorização para acesso a escopo/projeto específico.
/// </summary>
public sealed class HarnessScopeRequirement : IAuthorizationRequirement
{
    public required string Scope { get; init; }
}

/// <summary>
/// Requisito de autorização para permissão específica.
/// </summary>
public sealed class HarnessPermissionRequirement : IAuthorizationRequirement
{
    public required string Permission { get; init; }
}

/// <summary>
/// Requisito de autorização para operação administrativa.
/// </summary>
public sealed class HarnessAdminRequirement : IAuthorizationRequirement
{
    public required string Operation { get; init; } // "source:admin", "credential:admin", etc.
}