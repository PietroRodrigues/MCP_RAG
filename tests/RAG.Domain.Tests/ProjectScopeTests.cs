using RAG.Domain.Exceptions;
using RAG.Domain.ValueObjects;

namespace RAG.Domain.Tests;

public class ProjectScopeTests
{
    [Fact]
    public void Create_normaliza_espacos()
    {
        var scope = ProjectScope.Create("  MCP_RAG  ");

        Assert.Equal("MCP_RAG", scope.Name);
        Assert.Equal("MCP_RAG", scope.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_com_nome_vazio_lança_regra_de_dominio(string name)
    {
        Assert.Throws<DomainRuleException>(() => ProjectScope.Create(name));
    }

    [Fact]
    public void Create_com_nome_excessivo_lança_regra_de_dominio()
    {
        var name = new string('a', 129);

        Assert.Throws<DomainRuleException>(() => ProjectScope.Create(name));
    }

    [Fact]
    public void Escopos_iguares_sao_equivalentes_por_valor()
    {
        Assert.Equal(ProjectScope.Create("MCP_RAG"), ProjectScope.Create(" MCP_RAG "));
    }
}
