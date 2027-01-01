using Alma.Contracts;
using Alma.ProcessManager;

namespace Alma.Tray.Windows;

/// <summary>
/// Contexto da bandeja (doc, seção 10): baixo consumo, sem janelas permanentes, estado real
/// via health check com polling moderado (5s) e atualização imediata após ações.
/// "Sair" encerra apenas a interface — o serviço não é afetado.
/// </summary>
public sealed class TrayApplicationContext : ApplicationContext
{
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(5);

    private readonly NotifyIcon _notifyIcon;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly AlmaProcessManager _manager;

    private readonly ToolStripMenuItem _statusLine;
    private readonly ToolStripMenuItem _startItem;
    private readonly ToolStripMenuItem _stopItem;
    private readonly ToolStripMenuItem _restartItem;
    private readonly ToolStripMenuItem _checkMcpItem;
    private readonly ToolStripMenuItem _autostartItem;
    private readonly ToolStripMenuItem _openOnStartupItem;

    private AlmaServiceStatus _lastStatus = new(AlmaServiceState.Stopped, null, null, null, null);
    private bool _busy;

    public TrayApplicationContext(AlmaProcessManager? manager = null)
    {
        _manager = manager ?? new AlmaProcessManager();

        _statusLine = new ToolStripMenuItem("Status: consultando…") { Enabled = false };
        _startItem = new ToolStripMenuItem("Iniciar serviço", null, async (_, _) => await RunServiceActionAsync(_manager.StartAsync));
        _stopItem = new ToolStripMenuItem("Parar serviço", null, async (_, _) => await RunServiceActionAsync(_manager.StopAsync));
        _restartItem = new ToolStripMenuItem("Reiniciar serviço", null, async (_, _) => await RunServiceActionAsync(_manager.RestartAsync));
        _checkMcpItem = new ToolStripMenuItem("Verificar conexão MCP", null, async (_, _) => await CheckMcpAsync());
        _autostartItem = new ToolStripMenuItem("Iniciar com Windows", null, (_, _) => ToggleAutostart())
        {
            CheckOnClick = true,
            Checked = AutostartScheduler.Exists() == true,
        };
        _openOnStartupItem = new ToolStripMenuItem("Abrir ao iniciar", null, (_, _) => ToggleOpenOnStartup())
        {
            CheckOnClick = true,
            Checked = StartupShortcut.IsEnabled(),
        };

        var openStatus = new ToolStripMenuItem("Abrir painel de status", null, (_, _) => ShowStatusBalloon());
        var openLogs = new ToolStripMenuItem("Abrir logs", null, (_, _) => OpenLogs());
        var settings = new ToolStripMenuItem("Configurações", null, (_, _) => OpenSettings());
        var exit = new ToolStripMenuItem("Sair", null, (_, _) => ExitTray());

        var menu = new ContextMenuStrip();
        var header = new ToolStripMenuItem("ALMA") { Enabled = false };
        header.DropDownItems.Add(_statusLine);
        menu.Items.Add(header);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.AddRange([openStatus, _startItem, _stopItem, _restartItem, openLogs, _checkMcpItem, settings]);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.AddRange([_autostartItem, _openOnStartupItem]);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exit);

        _notifyIcon = new NotifyIcon
        {
            Text = "ALMA — Parado",
            Icon = IconFactory.For(AlmaServiceState.Stopped),
            ContextMenuStrip = menu,
            Visible = true,
        };

        _notifyIcon.DoubleClick += (_, _) => ShowStatusBalloon();

        _timer = new System.Windows.Forms.Timer { Interval = (int)PollingInterval.TotalMilliseconds };
        _timer.Tick += async (_, _) => await RefreshStatusAsync();
        _timer.Start();

        _ = RefreshStatusAsync();
    }

    private async Task RefreshStatusAsync()
    {
        if (_busy)
        {
            return;
        }

        try
        {
            ApplyStatus(await _manager.GetStatusAsync());
        }
        catch (Exception exception) when (exception is InvalidOperationException or HttpRequestException)
        {
            ApplyStatus(_lastStatus with { State = AlmaServiceState.Degraded, Detail = exception.Message });
        }
    }

    private void ApplyStatus(AlmaServiceStatus status)
    {
        var previousState = _lastStatus.State;
        _lastStatus = status;

        var icon = IconFactory.For(status.State);
        if (_notifyIcon.Icon is not null && !_notifyIcon.Icon.Equals(icon))
        {
            _notifyIcon.Icon = icon;
        }

        _notifyIcon.Text = TrayStateMapper.Tooltip(status);
        _statusLine.Text = $"{TrayStateMapper.StateLabel(status.State)} | PID {status.ProcessId?.ToString() ?? "—"}";

        _startItem.Enabled = !_busy && TrayMenuRules.CanStart(status.State);
        _stopItem.Enabled = !_busy && TrayMenuRules.CanStop(status.State);
        _restartItem.Enabled = !_busy && TrayMenuRules.CanRestart(status.State);
        _checkMcpItem.Enabled = !_busy && status.State is AlmaServiceState.Running or AlmaServiceState.Degraded;

        if (previousState != status.State && status.State is AlmaServiceState.Running or AlmaServiceState.Degraded or AlmaServiceState.Failed)
        {
            ShowBalloon(TrayStateMapper.StateLabel(status.State), 2500);
        }
    }

    private async Task RunServiceActionAsync(Func<CancellationToken, Task<AlmaServiceStatus>> action)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        ShowBalloon("Processando…", 1200);
        ApplyStatus(_lastStatus);

        try
        {
            var status = await action(CancellationToken.None);
            ApplyStatus(status);
            ShowBalloon(TrayStateMapper.StateLabel(status.State), 2000);
        }
        catch (Exception exception) when (exception is InvalidOperationException or HttpRequestException)
        {
            ShowBalloon($"Falha: {exception.Message}", 3000);
        }
        finally
        {
            _busy = false;
        }
    }

    private void ShowStatusBalloon()
    {
        ShowBalloon(
            $"{TrayStateMapper.StateLabel(_lastStatus.State)} — {_lastStatus.Detail ?? $"Endpoint: {_lastStatus.Endpoint ?? "—"}"}",
            2500);
    }

    private async Task CheckMcpAsync()
    {
        var status = await _manager.GetStatusAsync();
        ShowBalloon(
            status.State is AlmaServiceState.Running
                ? $"MCP acessível em {status.Endpoint} (health ok)."
                : $"Serviço {TrayStateMapper.StateLabel(status.State)}: endpoint indisponível.",
            2500);
    }

    private void ShowBalloon(string message, int timeoutMilliseconds)
    {
        _notifyIcon.BalloonTipTitle = "ALMA";
        _notifyIcon.BalloonTipText = message;
        _notifyIcon.ShowBalloonTip(timeoutMilliseconds);
    }

    private static void OpenLogs()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        AlmaPaths.EnsureRuntimeDirectories();
        var latest = Directory
            .EnumerateFiles(AlmaPaths.LogsDirectory, "service-*.log")
            .OrderDescending(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

        if (latest is null)
        {
            MessageBox.Show("Nenhum registro gravado ainda.", "ALMA", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = latest,
            UseShellExecute = true,
        });
    }

    private static void OpenSettings()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var executable = AlmaServiceLocator.ResolveExecutable();

        if (executable is not null)
        {
            System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{executable}\"");
            return;
        }

        MessageBox.Show(
            "O serviço usa o appsettings.json do executável instalado. Execute 'alma install' e edite o appsettings.json no diretório de instalação.",
            "ALMA", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ToggleAutostart()
    {
        if (_autostartItem.Checked)
        {
            var trigger = AutostartScheduler.ResolveTriggerCommand();
            if (trigger is null)
            {
                _autostartItem.Checked = false;
                ShowBalloon("Executável do serviço não localizado.", 3000);
                return;
            }

            var (code, output) = AutostartScheduler.Create(trigger);
            if (code != 0)
            {
                _autostartItem.Checked = false;
                ShowBalloon($"Falha ao habilitar autostart: {output.Trim()}", 3000);
            }
        }
        else
        {
            AutostartScheduler.Delete();
        }
    }

    private void ToggleOpenOnStartup()
    {
        var executable = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;

        if (executable is null || !File.Exists(executable))
        {
            _openOnStartupItem.Checked = false;
            ShowBalloon("Não foi possível identificar o executável da bandeja.", 3000);
            return;
        }

        if (_openOnStartupItem.Checked)
        {
            StartupShortcut.Enable(executable);
        }
        else
        {
            StartupShortcut.Disable();
        }
    }

    private void ExitTray()
    {
        // Encerra SOMENTE a interface (doc, seção 10) — o serviço não é afetado.
        _timer.Stop();
        _notifyIcon.Visible = false;
        Application.Exit();
    }
}
