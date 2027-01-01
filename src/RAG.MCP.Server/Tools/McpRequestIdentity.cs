using System.Security.Claims;

namespace RAG.MCP.Server.Tools;

/// <summary>
/// Obtém identidade/claims do principal autenticado (fonte única). Nunca confia em parâmetro do tool.
/// </summary>
public static class McpRequestIdentity
{
    private static readonly AsyncLocal<ClaimsPrincipal?> Current = new();

    public static void Set(ClaimsPrincipal? principal) => Current.Value = principal;

    public static ClaimsPrincipal? Principal => Current.Value;

    public static string? GetIdentity()
    {
        var user = Current.Value;
        if (user?.Identity?.IsAuthenticated != true)
            return null;

        return user.FindFirst("identity")?.Value
            ?? user.FindFirst(ClaimTypes.Name)?.Value
            ?? user.Identity?.Name;
    }

    public static IReadOnlyCollection<string> GetScopes()
    {
        var user = Current.Value;
        if (user?.Identity?.IsAuthenticated != true)
            return Array.Empty<string>();

        return user.FindAll("scope").Select(c => c.Value).Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static bool HasScope(string scope)
    {
        var user = Current.Value;
        if (user?.Identity?.IsAuthenticated != true) return false;
        return user.HasClaim(c => string.Equals(c.Type, "scope", StringComparison.OrdinalIgnoreCase) && string.Equals(c.Value, scope, StringComparison.OrdinalIgnoreCase));
    }

    public static bool HasPermission(string permission)
    {
        var user = Current.Value;
        if (user?.Identity?.IsAuthenticated != true) return false;
        return user.HasClaim(c => string.Equals(c.Type, "permission", StringComparison.OrdinalIgnoreCase) && string.Equals(c.Value, permission, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsAuthenticated => Current.Value?.Identity?.IsAuthenticated == true;
}
