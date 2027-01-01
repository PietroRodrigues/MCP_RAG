using Alma.Contracts;

namespace Alma.ProcessManager;

/// <summary>
/// Localiza o executável do serviço na ordem: instalação por usuário → irmão do executável
/// chamador → saída de build no repositório (modo desenvolvimento) → DLL via dotnet.
/// </summary>
public static class AlmaServiceLocator
{
    public static string? ResolveExecutable()
    {
        var candidates = new[]
        {
            Path.Combine(AlmaPaths.RootDirectory, "bin", "Alma.Service.exe"),
            Path.Combine(AppContext.BaseDirectory, "Alma.Service.exe"),
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        var developmentDll = ResolveDevelopmentDll();
        if (developmentDll is not null)
        {
            return developmentDll;
        }

        var dll = Path.Combine(AppContext.BaseDirectory, "Alma.Service.dll");
        return File.Exists(dll) ? dll : null;
    }

    /// <summary>Modo desenvolvimento: busca a saída de build do Alma.Service no repositório atual.</summary>
    private static string? ResolveDevelopmentDll()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RAG.sln")))
        {
            directory = directory.Parent;
        }

        if (directory is null || !File.Exists(Path.Combine(directory.FullName, "RAG.sln")))
        {
            return null;
        }

        var serviceRoot = Path.Combine(directory.FullName, "src", "Alma.Service", "bin");

        if (!Directory.Exists(serviceRoot))
        {
            return null;
        }

        return Directory
            .EnumerateFiles(serviceRoot, "Alma.Service.dll", SearchOption.AllDirectories)
            .OrderByDescending(path => File.GetLastWriteTimeUtc(path))
            .Select(path => !path.Contains("obj", StringComparison.OrdinalIgnoreCase) ? PreferAppHost(path) : null)
            .FirstOrDefault(candidate => candidate is not null);
    }

    /// <summary>Prefere o apphost .exe (não depende do dotnet no PATH); cai para a DLL.</summary>
    private static string PreferAppHost(string dllPath)
    {
        var appHost = Path.Combine(Path.GetDirectoryName(dllPath)!, "Alma.Service.exe");
        return File.Exists(appHost) ? appHost : dllPath;
    }
}
