using Alma.Contracts;

namespace Alma.Tray.Windows.Tests;

public class TrayRulesTests
{
    [Theory]
    [InlineData(AlmaServiceState.Running, 0)]      // verde
    [InlineData(AlmaServiceState.Stopped, 1)]      // cinza
    [InlineData(AlmaServiceState.Starting, 2)]     // amarelo
    [InlineData(AlmaServiceState.Degraded, 2)]     // amarelo (recuperação)
    [InlineData(AlmaServiceState.Failed, 3)]       // vermelho
    public void StatusColor_mapeia_estados_para_cores(AlmaServiceState state, int expectedColor)
    {
        Assert.Equal(expectedColor, TrayStateMapper.StatusColor(state));
    }

    [Theory]
    [InlineData(AlmaServiceState.Running, "Em execução")]
    [InlineData(AlmaServiceState.Stopped, "Parado")]
    [InlineData(AlmaServiceState.Starting, "Inicializando")]
    [InlineData(AlmaServiceState.Degraded, "Em recuperação")]
    [InlineData(AlmaServiceState.Failed, "Com falha")]
    public void StateLabel_rotula_os_cinco_estados_do_documento(AlmaServiceState state, string expected)
    {
        Assert.Equal(expected, TrayStateMapper.StateLabel(state));
    }

    [Fact]
    public void Menu_deixar_de_iniciar_quando_ja_esta_rodando_e_permitir_quando_parado()
    {
        Assert.False(TrayMenuRules.CanStart(AlmaServiceState.Running));
        Assert.False(TrayMenuRules.CanStart(AlmaServiceState.Starting));
        Assert.True(TrayMenuRules.CanStart(AlmaServiceState.Stopped));
        Assert.True(TrayMenuRules.CanStart(AlmaServiceState.Failed));
    }

    [Fact]
    public void Menu_deixar_de_parar_quando_ja_esta_parado()
    {
        Assert.True(TrayMenuRules.CanStop(AlmaServiceState.Running));
        Assert.True(TrayMenuRules.CanStop(AlmaServiceState.Degraded));
        Assert.False(TrayMenuRules.CanStop(AlmaServiceState.Stopped));
        Assert.False(TrayMenuRules.CanStop(AlmaServiceState.Failed));
    }

    [Fact]
    public void Menu_deixar_de_reiniciar_quando_nao_ha_servico()
    {
        Assert.True(TrayMenuRules.CanRestart(AlmaServiceState.Running));
        Assert.True(TrayMenuRules.CanRestart(AlmaServiceState.Degraded));
        Assert.False(TrayMenuRules.CanRestart(AlmaServiceState.Stopped));
        Assert.False(TrayMenuRules.CanRestart(AlmaServiceState.Starting));
    }

    [Fact]
    public void Tooltip_reflete_estado_e_detalhe()
    {
        var status = new AlmaServiceStatus(AlmaServiceState.Degraded, 42, "http://127.0.0.1:5054", null, "sem health");

        Assert.Contains("Em recuperação", TrayStateMapper.Tooltip(status));
        Assert.Contains("sem health", TrayStateMapper.Tooltip(status));
    }

    [Fact]
    public void Atalho_de_startup_tem_caminho_e_conteudo_previsiveis()
    {
        var content = StartupShortcut.ShortcutContent(@"C:\Alma\bin\Alma.Tray.Windows.exe");

        Assert.Contains(@"start """" ""C:\Alma\bin\Alma.Tray.Windows.exe""", content, StringComparison.Ordinal);
        Assert.EndsWith(".cmd", StartupShortcut.ShortcutPath("alvo"), StringComparison.Ordinal);
    }
}
