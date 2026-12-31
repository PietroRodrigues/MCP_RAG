using RAG.Domain.Entities;
using RAG.Domain.Exceptions;
using RAG.Domain.ValueObjects;

namespace RAG.Domain.Tests;

public class SourceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);
    private static readonly ProjectScope Scope = ProjectScope.Create("MCP_RAG");

    [Fact]
    public void Create_com_caminho_absoluto_inicia_nao_autorizada()
    {
        var root = Path.GetTempPath();

        var source = Source.Create(Guid.NewGuid(), $"  {root}  ", Scope, Now);

        Assert.Equal(root, source.RootPath);
        Assert.Equal(Scope, source.Scope);
        Assert.False(source.IsAuthorized);
        Assert.Null(source.AuthorizedAt);
    }

    [Fact]
    public void Create_com_caminho_relativo_lança_regra_de_dominio()
    {
        Assert.Throws<DomainRuleException>(() => Source.Create(Guid.NewGuid(), "Docs/../secreto", Scope, Now));
    }

    [Fact]
    public void Create_sem_escopo_lança_exceção()
    {
        Assert.Throws<ArgumentNullException>(() => Source.Create(Guid.NewGuid(), Path.GetTempPath(), null!, Now));
    }

    [Fact]
    public void Authorize_registra_momento_e_Revoke_revoga_autorizacao()
    {
        var source = Source.Create(Guid.NewGuid(), Path.GetTempPath(), Scope, Now);

        var authorized = source.Authorize(Now.AddMinutes(1));

        Assert.True(authorized.IsAuthorized);
        Assert.Equal(Now.AddMinutes(1), authorized.AuthorizedAt);
        Assert.Same(authorized, authorized.Authorize(Now.AddMinutes(2)));

        var revoked = authorized.Revoke();

        Assert.False(revoked.IsAuthorized);
        Assert.Same(revoked, revoked.Revoke());
    }
}
