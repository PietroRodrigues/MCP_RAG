using RAG.Domain.Exceptions;
using RAG.Memory;

namespace RAG.Application.Tests;

public class MemoryPipelineOptionsTests
{
    [Fact]
    public void Default_mantem_limiares_conservadores()
    {
        var options = MemoryPipelineOptions.Default;

        Assert.Equal(0.92, options.DuplicateThreshold);
        Assert.Equal(0.75, options.RelatedThreshold);
        Assert.Equal(0.5, options.MinimumConfidenceForActive);
        Assert.Equal(12, options.MinimumContentLength);
        Assert.Equal(5, options.RecallDepth);
    }

    [Fact]
    public void Create_com_limiares_validos_aceita_configuração()
    {
        var options = MemoryPipelineOptions.Create(0.9, 0.6, 0.4, 20, 3);

        Assert.Equal(0.9, options.DuplicateThreshold);
        Assert.Equal(0.6, options.RelatedThreshold);
        Assert.Equal(20, options.MinimumContentLength);
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(-0.1)]
    public void Create_com_limiar_fora_do_intervalo_lança_regra_de_dominio(double threshold) =>
        Assert.Throws<DomainRuleException>(() => MemoryPipelineOptions.Create(threshold, 0.5, 0.5, 12, 5));

    [Fact]
    public void Create_com_relacionamento_acima_da_duplicidade_lança_regra_de_dominio() =>
        Assert.Throws<DomainRuleException>(() => MemoryPipelineOptions.Create(0.8, 0.9, 0.5, 12, 5));

    [Fact]
    public void Create_com_tamanho_minimo_invalido_lança_regra_de_dominio() =>
        Assert.Throws<DomainRuleException>(() => MemoryPipelineOptions.Create(0.9, 0.7, 0.5, 0, 5));
}
