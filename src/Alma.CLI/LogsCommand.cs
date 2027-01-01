using Alma.Contracts;

namespace Alma.CLI;

/// <summary>Exibe os registros do serviço gravados pelo gerenciador de processos.</summary>
public static class LogsCommand
{
    public static int Run(string[] args)
    {
        var follow = args.Any(a => a.Equals("--follow", StringComparison.OrdinalIgnoreCase));

        var file = ResolveLogFile();
        if (file is null)
        {
            Console.WriteLine("Nenhum registro disponível ainda (o serviço não foi iniciado pelo gerenciador).");
            return 0;
        }

        Console.WriteLine($"Arquivo: {file}");

        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        var lastLength = stream.Length;
        var content = reader.ReadToEnd();
        Console.Write(content);

        if (!follow)
        {
            return 0;
        }

        Console.WriteLine("(acompanhando — Ctrl+C para sair)");
        while (true)
        {
            Thread.Sleep(TimeSpan.FromSeconds(1));
            try
            {
                var length = new FileInfo(file).Length;
                if (length <= lastLength)
                {
                    continue;
                }

                using var followStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                followStream.Seek(lastLength, SeekOrigin.Begin);
                using var followReader = new StreamReader(followStream);
                Console.Write(followReader.ReadToEnd());
                lastLength = length;
            }
            catch (IOException)
            {
                // Arquivo em rotação/uso: tenta novamente no próximo ciclo.
            }
        }
    }

    private static string? ResolveLogFile()
    {
        var directory = AlmaPaths.LogsDirectory;

        if (!Directory.Exists(directory))
        {
            return null;
        }

        return Directory
            .EnumerateFiles(directory, "service-*.log")
            .OrderDescending(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }
}
