using RAG.Domain.ValueObjects;
using RAG.Host.Configuration;
using RAG.Host.Security;

namespace RAG.Integration.Tests;

public class ScopeAuthorizerTests
{
    private static readonly ProjectScope Scope = ProjectScope.Create("MCP_RAG");

    [Fact]
    public async Task Desativada_permite_qualquer_escopo()
    {
        var authorizer = new ConfiguredScopeAuthorizer(new RagAuthorizationOptions { Enabled = false });

        Assert.True(await authorizer.IsAllowedAsync(null, Scope));
        Assert.True(await authorizer.IsAllowedAsync("harness-desconhecido", Scope));
    }

    [Fact]
    public async Task Ativada_permite_apenas_identidades_e_escopos_configurados()
    {
        var authorizer = new ConfiguredScopeAuthorizer(new RagAuthorizationOptions
        {
            Enabled = true,
            Identities = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["harness-a"] = ["MCP_RAG"],
            },
        });

        Assert.True(await authorizer.IsAllowedAsync("harness-a", Scope));
        Assert.True(await authorizer.IsAllowedAsync("HARNESS-A", Scope));
    }

    [Fact]
    public async Task Ativada_nega_identidade_desconhecida_sem_identidade_e_escopo_nao_listado()
    {
        var authorizer = new ConfiguredScopeAuthorizer(new RagAuthorizationOptions
        {
            Enabled = true,
            Identities = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["harness-a"] = ["MCP_RAG"],
            },
        });

        Assert.False(await authorizer.IsAllowedAsync("harness-b", Scope));
        Assert.False(await authorizer.IsAllowedAsync(null, Scope));
        Assert.False(await authorizer.IsAllowedAsync("harness-a", ProjectScope.Create("OutroProjeto")));
    }
}
