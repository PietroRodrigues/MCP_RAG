namespace Alma.ProcessManager;

/// <summary>
/// Persistência do PID da instância em execução. Permite identificar precisamente o processo
/// do ALMA (nada de encerramentos genéricos) e detectar PIDs obsoletos.
/// </summary>
public sealed class PidFileStore
{
    private readonly string _path;

    public PidFileStore(string path)
    {
        _path = path ?? throw new ArgumentNullException(nameof(path));
    }

    /// <summary>Lê o PID persistido; <c>null</c> quando ausente ou inválido.</summary>
    public int? Read()
    {
        try
        {
            var content = File.ReadAllText(_path).Trim();

            return int.TryParse(content, out var pid) && pid > 0
                ? pid
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Grava o PID de forma atômica (escrita em temporário + substituição).</summary>
    public void Write(int pid)
    {
        if (pid <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pid));
        }

        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, pid.ToString(System.Globalization.CultureInfo.InvariantCulture));
        File.Move(temporary, _path, overwrite: true);
    }

    /// <summary>Remove o arquivo de PID se existir.</summary>
    public void Clear()
    {
        try
        {
            File.Delete(_path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Arquivo de PID não pode bloquear o gerenciamento.
        }
    }
}
