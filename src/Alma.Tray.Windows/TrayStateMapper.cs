using Alma.Contracts;

namespace Alma.Tray.Windows;

/// <summary>Apresentação derivada do estado do serviço (função pura, testável).</summary>
public static class TrayStateMapper
{
    /// <summary>Cor de status do ícone: verde (ok), cinza (parado), amarelo (inicializando/recuperando), vermelho (falha).</summary>
    public static int StatusColor(AlmaServiceState state) => state switch
    {
        AlmaServiceState.Running => 0,     // verde
        AlmaServiceState.Stopped => 1,     // cinza
        AlmaServiceState.Starting => 2,    // amarelo
        AlmaServiceState.Degraded => 2,    // amarelo (em recuperação)
        AlmaServiceState.Failed => 3,      // vermelho
        _ => 1,
    };

    public static string StateLabel(AlmaServiceState state) => state switch
    {
        AlmaServiceState.Running => "Em execução",
        AlmaServiceState.Stopped => "Parado",
        AlmaServiceState.Starting => "Inicializando",
        AlmaServiceState.Degraded => "Em recuperação",
        AlmaServiceState.Failed => "Com falha",
        _ => "Parado",
    };

    /// <summary>Rótulo do ícone na bandeja (tooltip).</summary>
    public static string Tooltip(AlmaServiceStatus status) =>
        $"ALMA — {StateLabel(status.State)}{(status.Detail is null ? string.Empty : $" ({status.Detail})")}";
}

/// <summary>Regras de habilitação do menu por estado (função pura, testável).</summary>
public static class TrayMenuRules
{
    public static bool CanStart(AlmaServiceState state) =>
        state is AlmaServiceState.Stopped or AlmaServiceState.Failed;

    public static bool CanStop(AlmaServiceState state) =>
        state is AlmaServiceState.Running or AlmaServiceState.Degraded;

    public static bool CanRestart(AlmaServiceState state) =>
        state is AlmaServiceState.Running or AlmaServiceState.Degraded;
}
