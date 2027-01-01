using Microsoft.AspNetCore.Authorization;
using RAG.Host.Security.Authorization;

namespace RAG.Host.Security.Authorization;

/// <summary>
/// Políticas de autorização padronizadas para o ALMA.
/// </summary>
public static class HarnessPolicies
{
    /// <summary>
    /// Prefixo das políticas.
    /// </summary>
    public const string Prefix = "Harness";

    /// <summary>
    /// Política: requer autenticação válida (qualquer token válido).
    /// </summary>
    public const string Authenticated = $"{Prefix}.Authenticated";

    /// <summary>
    /// Política: requer escopo específico.
    /// </summary>
    public static string Scope(string scope) => $"{Prefix}.Scope.{scope}";

    /// <summary>
    /// Política: requer permissão específica.
    /// </summary>
    public static string Permission(string permission) => $"{Prefix}.Permission.{permission}";

    /// <summary>
    /// Política: requer operação administrativa.
    /// </summary>
    public static string Admin(string operation) => $"{Prefix}.Admin.{operation}";

    /// <summary>
    /// Política: requer escopo E permissão (para ferramentas MCP).
    /// </summary>
    public static string McpTool(string scope, string permission) => $"{Prefix}.McpTool.{scope}.{permission}";

    // Políticas pré-definidas para permissões padrão
    public const string MemoryRead = $"{Prefix}.Permission.memory:read";
    public const string MemoryWrite = $"{Prefix}.Permission.memory:write";
    public const string MemoryDelete = $"{Prefix}.Permission.memory:delete";
    public const string DocumentRead = $"{Prefix}.Permission.document:read";
    public const string SourceAdmin = $"{Prefix}.Admin.source:admin";
    public const string CredentialAdmin = $"{Prefix}.Admin.credential:admin";

    /// <summary>
    /// Configura todas as políticas padrão no AuthorizationOptions.
    /// </summary>
    public static void Configure(AuthorizationOptions options)
    {
        // Autenticado (qualquer token válido)
        options.AddPolicy(Authenticated, policy =>
            policy.RequireAuthenticatedUser());

        // Permissões individuais
        options.AddPolicy(MemoryRead, policy =>
            policy.RequireAuthenticatedUser().RequireClaim("permission", "memory:read"));

        options.AddPolicy(MemoryWrite, policy =>
            policy.RequireAuthenticatedUser().RequireClaim("permission", "memory:write"));

        options.AddPolicy(MemoryDelete, policy =>
            policy.RequireAuthenticatedUser().RequireClaim("permission", "memory:delete"));

        options.AddPolicy(DocumentRead, policy =>
            policy.RequireAuthenticatedUser().RequireClaim("permission", "document:read"));

        // Admin
        options.AddPolicy(SourceAdmin, policy =>
            policy.RequireAuthenticatedUser().RequireClaim("permission", "source:admin"));

        options.AddPolicy(CredentialAdmin, policy =>
            policy.RequireAuthenticatedUser().RequireClaim("permission", "credential:admin"));

        // Políticas dinâmicas por escopo são registradas sob demanda via AddScopePolicy
    }

    /// <summary>
    /// Adiciona política para um escopo específico (chamado dinamicamente).
    /// </summary>
    public static void AddScopePolicy(AuthorizationOptions options, string scope, string? permission = null)
    {
        var policyName = permission is null
            ? Scope(scope)
            : McpTool(scope, permission);

        options.AddPolicy(policyName, policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireClaim("scope", scope);
            
            if (permission is not null)
            {
                policy.RequireClaim("permission", permission);
            }
        });
    }
}