using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.Exceptions;
using RAG.Domain.ValueObjects;

namespace RAG.Domain.Tests;

public class MemoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly ProjectScope Scope = ProjectScope.Create("MCP_RAG");

    [Fact]
    public void Create_com_dados_validos_inicia_como_candidate_versao_1()
    {
        var memory = Memory.Create(
            Guid.NewGuid(),
            MemoryCategory.Semantic,
            "  Projeto usa .NET 10 com SQLite local.  ",
            Scope,
            Provenance.User,
            confidence: 0.9,
            importance: 0.7,
            utcNow: Now);

        Assert.Equal(MemoryStatus.Candidate, memory.Status);
        Assert.Equal(1, memory.Version);
        Assert.Equal("Projeto usa .NET 10 com SQLite local.", memory.Content);
        Assert.Equal(Now, memory.CreatedAt);
        Assert.Equal(Now, memory.UpdatedAt);
        Assert.Null(memory.SupersedesId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_com_conteudo_vazio_lança_regra_de_dominio(string? content)
    {
        Assert.Throws<DomainRuleException>(() => Memory.Create(
            Guid.NewGuid(),
            MemoryCategory.Episodic,
            content!,
            Scope,
            Provenance.User,
            0.5,
            0.5,
            Now));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    public void Create_com_confianca_fora_do_intervalo_lança_regra_de_dominio(double confidence)
    {
        Assert.Throws<DomainRuleException>(() => Memory.Create(
            Guid.NewGuid(),
            MemoryCategory.Procedural,
            "Preferência de trabalho.",
            Scope,
            Provenance.User,
            confidence,
            0.5,
            Now));
    }

    [Fact]
    public void Create_com_identificador_vazio_lança_regra_de_dominio()
    {
        Assert.Throws<DomainRuleException>(() => Memory.Create(
            Guid.Empty,
            MemoryCategory.Contextual,
            "Estado do projeto.",
            Scope,
            Provenance.Agent,
            0.5,
            0.5,
            Now));
    }

    [Fact]
    public void TransitionTo_segue_o_ciclo_de_vida_documentado()
    {
        var memory = Memory.Create(
            Guid.NewGuid(),
            MemoryCategory.Semantic,
            "Conhecimento estável.",
            Scope,
            Provenance.User,
            0.8,
            0.6,
            Now,
            status: MemoryStatus.Active);

        var superseded = memory.TransitionTo(MemoryStatus.Superseded, Now.AddHours(1));

        Assert.Equal(MemoryStatus.Superseded, superseded.Status);
        Assert.Equal(Now.AddHours(1), superseded.UpdatedAt);
        Assert.Equal(Now, superseded.CreatedAt);
        Assert.False(superseded.CanTransitionTo(MemoryStatus.Active));
    }

    [Fact]
    public void TransitionTo_invalida_lança_regra_de_dominio()
    {
        var memory = Memory.Create(
            Guid.NewGuid(),
            MemoryCategory.Semantic,
            "Conhecimento estável.",
            Scope,
            Provenance.User,
            0.8,
            0.6,
            Now,
            status: MemoryStatus.Discarded);

        Assert.False(memory.CanTransitionTo(MemoryStatus.Active));
        Assert.Throws<DomainRuleException>(() => memory.TransitionTo(MemoryStatus.Active, Now));
    }

    [Fact]
    public void UpdateContent_incrementa_versao_e_preserva_estado()
    {
        var memory = Memory.Create(
            Guid.NewGuid(),
            MemoryCategory.Contextual,
            "Fase 3 concluída.",
            Scope,
            Provenance.User,
            0.7,
            0.5,
            Now,
            status: MemoryStatus.Active);

        var updated = memory.UpdateContent("Fase 4 concluída.", 0.95, Now.AddMinutes(30));

        Assert.Equal(2, updated.Version);
        Assert.Equal("Fase 4 concluída.", updated.Content);
        Assert.Equal(0.95, updated.Confidence);
        Assert.Equal(MemoryStatus.Active, updated.Status);
        Assert.Equal(Now.AddMinutes(30), updated.UpdatedAt);
    }
}
