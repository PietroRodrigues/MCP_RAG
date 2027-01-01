using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using RAG.Host.Security.Authorization;

namespace RAG.Host.Security.Authorization;

/// <summary>
/// Handler para requisito de escopo.
/// </summary>
public sealed class HarnessScopeHandler : AuthorizationHandler<HarnessScopeRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        HarnessScopeRequirement requirement)
    {
        var hasScope = context.User.HasClaim(c => c.Type == "scope" && 
            string.Equals(c.Value, requirement.Scope, StringComparison.OrdinalIgnoreCase));

        if (hasScope)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Handler para requisito de permissão.
/// </summary>
public sealed class HarnessPermissionHandler : AuthorizationHandler<HarnessPermissionRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        HarnessPermissionRequirement requirement)
    {
        var hasPermission = context.User.HasClaim(c => c.Type == "permission" && 
            string.Equals(c.Value, requirement.Permission, StringComparison.OrdinalIgnoreCase));

        if (hasPermission)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Handler para requisito administrativo.
/// </summary>
public sealed class HarnessAdminHandler : AuthorizationHandler<HarnessAdminRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        HarnessAdminRequirement requirement)
    {
        var hasAdminPermission = context.User.HasClaim(c => c.Type == "permission" && 
            string.Equals(c.Value, requirement.Operation, StringComparison.OrdinalIgnoreCase));

        if (hasAdminPermission)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Handler combinado: exige autenticação + escopo + permissão (para ferramentas MCP).
/// </summary>
public sealed class HarnessMcpToolHandler : AuthorizationHandler<HarnessScopeRequirement, HarnessPermissionRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        HarnessScopeRequirement scopeRequirement,
        HarnessPermissionRequirement permissionRequirement)
    {
        // Precisa ter ambos: o escopo E a permissão
        var hasScope = context.User.HasClaim(c => c.Type == "scope" && 
            string.Equals(c.Value, scopeRequirement.Scope, StringComparison.OrdinalIgnoreCase));

        var hasPermission = context.User.HasClaim(c => c.Type == "permission" && 
            string.Equals(c.Value, permissionRequirement.Permission, StringComparison.OrdinalIgnoreCase));

        if (hasScope && hasPermission)
        {
            context.Succeed(scopeRequirement);
            context.Succeed(permissionRequirement);
        }

        return Task.CompletedTask;
    }
}