using System.Text.Json;
using System.Text.Json.Nodes;
using Alma.Contracts;
using RAG.Infrastructure.Security;

namespace Alma.CLI;

/// <summary>
/// Gestão de acesso em rede local (doc, seções 11 e 21-Fase 7): modo local (loopback) por padrão;
/// LAN é opção EXPLÍCITA com autenticação obrigatória e HTTPS via certificado PFX.
/// Edita o appsettings.json da instalação do serviço — nunca habilita rede insegura.
/// </summary>
public static class NetworkCommands
{
    private static string InstalledAppSettings => Path.Combine(
        AlmaPaths.RootDirectory, "bin", "appsettings.json");

    public static async Task<int> RunAsync(string[] args)
    {
        var subcommand = args.FirstOrDefault()?.Trim().ToLowerInvariant();
        var rest = args.Skip(1).ToArray();

        return subcommand switch
        {
            "status" => Status(),
            "enable" => await EnableAsync(rest),
            "disable" => await DisableAsync(),
            _ => Usage(),
        };
    }

    private static int Status()
    {
        if (!File.Exists(InstalledAppSettings))
        {
            Console.WriteLine("Instalação não encontrada (modo local de desenvolvimento).");
            Console.WriteLine("Modo efetivo: local (loopback http://127.0.0.1:5054, autenticação opcional).");
            return 0;
        }

        var root = ReadSettings();

        var mode = GetString(root, "Rag", "Network", "Mode") ?? "local";
        var authEnabled = GetBool(root, "Rag", "Authentication", "Enabled") == true;

        Console.WriteLine($"Configuração: {InstalledAppSettings}");
        Console.WriteLine($"Modo:        {mode}");
        Console.WriteLine($"Auth:        {(authEnabled ? "habilitada (obrigatória em LAN)" : "desabilitada")}");

        if (string.Equals(mode, "lan", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine($"Interface:   {GetString(root, "Rag", "Network", "Host") ?? "—"}");
            Console.WriteLine($"Porta:       {GetInt(root, "Rag", "Network", "Port") ?? 5054} (HTTPS)");
            Console.WriteLine($"Certificado: {GetString(root, "Rag", "Network", "HttpsCertificatePath") ?? "—"}");
        }

        return 0;
    }

    private static async Task<int> EnableAsync(string[] args)
    {
        if (!File.Exists(InstalledAppSettings))
        {
            Console.Error.WriteLine("Instalação não encontrada. Execute 'alma install' antes de habilitar a rede.");
            return 1;
        }

        string? host = null;
        string? certificate = null;
        string? password = null;
        var port = 5054;

        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index].ToLowerInvariant())
            {
                case "--host" when index + 1 < args.Length:
                    host = args[++index];
                    break;
                case "--cert" when index + 1 < args.Length:
                    certificate = args[++index];
                    break;
                case "--password" when index + 1 < args.Length:
                    password = args[++index];
                    break;
                case "--port" when index + 1 < args.Length && int.TryParse(args[index + 1], out var parsed):
                    port = parsed;
                    index++;
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(host) || !System.Net.IPAddress.TryParse(host, out _))
        {
            Console.Error.WriteLine("Uso: alma network enable --host <IP-da-interface> --cert <arquivo.pfx> [--password <senha>] [--port N]");
            return 1;
        }

        if (string.Equals(host, "0.0.0.0", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("0.0.0.0 expõe em todas as interfaces e NÃO é aceito por esta política (doc, seção 11). Informe o IP específico.");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(certificate) || !File.Exists(certificate))
        {
            Console.Error.WriteLine("Certificado PFX obrigatório para HTTPS no modo lan (--cert <arquivo.pfx>).");
            return 1;
        }

        var root = ReadSettings();

        SetPath(root, ["Rag", "Network", "Mode"], "lan");
        SetPath(root, ["Rag", "Network", "Host"], host);
        SetPath(root, ["Rag", "Network", "Port"], port);
        SetPath(root, ["Rag", "Network", "HttpsCertificatePath"], Path.GetFullPath(certificate));
        if (!string.IsNullOrEmpty(password))
        {
            SetPath(root, ["Rag", "Network", "HttpsCertificatePassword"], password);
        }

        // Autenticação é OBRIGATÓRIA em rede (doc, seção 11) — o host recusa subir sem ela.
        SetPath(root, ["Rag", "Authentication", "Enabled"], true);

        if (string.IsNullOrWhiteSpace(GetString(root, "Rag", "Authentication", "SigningKeyBase64")))
        {
            SigningKeyProtector.GenerateAndStore();
            Console.WriteLine("Chave de assinatura gerada e protegida com DPAPI (persistida apenas cifrada, por usuário).");
        }

        WriteSettings(root);

        Console.WriteLine($"Acesso em LAN habilitado: https://{host}:{port}/mcp (autenticação obrigatória).");
        Console.WriteLine("Credenciais por Harness: 'alma credential create <identity> --scope <escopo>'.");
        Console.WriteLine("Reinicie o serviço para aplicar: 'alma restart'.");
        Console.WriteLine();
        Console.WriteLine("Importante: para acesso de fora da LAN, use VPN/túnel — o endpoint NÃO deve ficar exposto à internet.");

        await Task.CompletedTask;
        return 0;
    }

    private static async Task<int> DisableAsync()
    {
        if (!File.Exists(InstalledAppSettings))
        {
            Console.Error.WriteLine("Instalação não encontrada.");
            return 1;
        }

        var root = ReadSettings();
        SetPath(root, ["Rag", "Network", "Mode"], "local");
        SetPath(root, ["Rag", "Network", "Host"], string.Empty);
        SetPath(root, ["Rag", "Authentication", "Enabled"], false);
        WriteSettings(root);

        Console.WriteLine("Modo local restaurado (loopback). Reinicie o serviço para aplicar: 'alma restart'.");
        await Task.CompletedTask;
        return 0;
    }

    private static JsonObject ReadSettings()
    {
        var content = File.ReadAllText(InstalledAppSettings);
        return (JsonNode.Parse(content) as JsonObject)
            ?? throw new InvalidOperationException("appsettings.json inválido (raiz não é objeto).");
    }

    private static void WriteSettings(JsonObject root)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        File.WriteAllText(InstalledAppSettings, JsonSerializer.Serialize(root, options));
    }

    private static string? GetString(JsonObject root, params string[] path)
    {
        var node = Navigate(root, path)[path[^1]];
        return node is JsonValue value ? value.GetValue<string>() : null;
    }

    private static int? GetInt(JsonObject root, params string[] path)
    {
        var node = Navigate(root, path)[path[^1]];
        return node is JsonValue value ? value.GetValue<int>() : null;
    }

    private static bool? GetBool(JsonObject root, params string[] path)
    {
        var node = Navigate(root, path)[path[^1]];
        return node is JsonValue value ? value.GetValue<bool>() : null;
    }

    /// <summary>Navega/cria o caminho no objeto JSON.</summary>
    private static JsonObject Navigate(JsonObject root, string[] path)
    {
        var current = root;

        foreach (var segment in path.Take(path.Length - 1))
        {
            if (current[segment] is not JsonObject child)
            {
                child = new JsonObject();
                current[segment] = child;
            }

            current = child;
        }

        return current;
    }

    private static void SetPath(JsonObject root, string[] path, JsonNode value)
    {
        var parent = Navigate(root, path);
        parent[path[^1]] = value;
    }

    private static void SetPath(JsonObject root, string[] path, string value) =>
        SetPath(root, path, JsonValue.Create(value));

    private static void SetPath(JsonObject root, string[] path, int value) =>
        SetPath(root, path, JsonValue.Create(value));

    private static void SetPath(JsonObject root, string[] path, bool value) =>
        SetPath(root, path, JsonValue.Create(value));

    private static int Usage()
    {
        Console.Error.WriteLine("Uso: alma network <status|enable|disable>");
        return 1;
    }
}
