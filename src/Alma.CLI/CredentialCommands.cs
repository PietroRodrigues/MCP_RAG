using System.Text.Json;
using Alma.ProcessManager;
using RAG.Infrastructure.Security;
using RAG.Infrastructure.Persistence;
using RAG.Infrastructure.Security.Tokens;
using RAG.Infrastructure.Security.Tokens.Models;

namespace Alma.CLI;

/// <summary>
/// Emissão e administração de credenciais individuais por Harness (doc, seções 11/20).
/// O token em claro é exibido EXATAMENTE uma vez; o banco guarda apenas hash+salt.
/// Usa a mesma chave de assinatura do serviço (config explícita, DPAPI ou derivação local).
/// </summary>
public static class CredentialCommands
{
    public static async Task<int> RunAsync(string[] args)
    {
        var subcommand = args.FirstOrDefault()?.Trim().ToLowerInvariant();
        var rest = args.Skip(1).ToArray();

        return subcommand switch
        {
            "create" => await CreateAsync(rest),
            "list" => await ListAsync(),
            "revoke" => await RevokeAsync(rest),
            _ => CredentialUsage(),
        };
    }

    private static int CredentialUsage()
    {
        Console.Error.WriteLine("Uso: alma credential <create|list|revoke>");
        return 1;
    }

    private static async Task<int> CreateAsync(string[] args)
    {
        var identity = args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal));
        var scopes = ExtractValues(args, "--scope");
        var permissions = ExtractValues(args, "--permission");
        var expirationHours = ParseOptionalInt(ExtractValue(args, "--expires-in-hours"));

        if (string.IsNullOrWhiteSpace(identity))
        {
            Console.Error.WriteLine("Uso: alma credential create <identity> --scope <escopo> [--scope ...] [--permission p1 --permission p2] [--expires-in-hours N]");
            return 1;
        }

        if (scopes.Count == 0)
        {
            Console.Error.WriteLine("Ao menos um --scope é obrigatório (credencial sem escopo não acessa nada).");
            return 1;
        }

        await using var workspace = await CredentialWorkspace.OpenAsync();

        var credentialId = Guid.NewGuid();
        var generated = workspace.Generator.GenerateToken(credentialId);

        await workspace.Store.CreateAsync(new HarnessCredential
        {
            Id = credentialId,
            Identity = identity,
            TokenHash = generated.TokenHash,
            Salt = generated.Salt,
            Scopes = scopes,
            Permissions = permissions.Count > 0 ? permissions : [.. DefaultPermissions()],
            CreatedAt = DateTimeOffset.UtcNow,
            ExpiresAt = expirationHours is { } hours ? DateTimeOffset.UtcNow.AddHours(hours) : null,
        });

        Console.WriteLine($"Credencial criada para '{identity}'.");
        Console.WriteLine($"Id:      {credentialId}");
        Console.WriteLine($"Escopos: {string.Join(", ", scopes)}");
        Console.WriteLine($"Permissões: {string.Join(", ", permissions.Count > 0 ? permissions : DefaultPermissions())}");
        if (expirationHours is { } e)
        {
            Console.WriteLine($"Expira em: {e}h");
        }
        Console.WriteLine();
        Console.WriteLine("TOKEN (exibido uma única vez — armazenamos apenas hash; guarde em segredo):");
        Console.WriteLine(generated.Token);
        return 0;
    }

    private static async Task<int> ListAsync()
    {
        await using var workspace = await CredentialWorkspace.OpenAsync();
        var credentials = await workspace.Store.ListActiveAsync();

        if (credentials.Count == 0)
        {
            Console.WriteLine("Nenhuma credencial ativa.");
            return 0;
        }

        foreach (var credential in credentials)
        {
            Console.WriteLine($"{credential.Id} | {credential.Identity,-20} | escopos: {string.Join(",", credential.Scopes)} | expira: {credential.ExpiresAt?.ToString("O") ?? "—"}");
        }

        return 0;
    }

    private static async Task<int> RevokeAsync(string[] args)
    {
        var token = args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal));
        if (!Guid.TryParse(token, out var id))
        {
            Console.Error.WriteLine("Uso: alma credential revoke <id>");
            return 1;
        }

        await using var workspace = await CredentialWorkspace.OpenAsync();
        await workspace.Store.RevokeAsync(id, "revogada via CLI");
        Console.WriteLine($"Credencial {id} revogada.");
        return 0;
    }

    private static IReadOnlyList<string> DefaultPermissions() => new[]
    {
        "memory:read", "memory:write", "memory:delete", "document:read",
    };

    private static List<string> ExtractValues(string[] args, string flag)
    {
        var values = new List<string>();
        for (var index = 0; index < args.Length; index++)
        {
            if (args[index].Equals(flag, StringComparison.OrdinalIgnoreCase) && index + 1 < args.Length)
            {
                values.Add(args[index + 1]);
            }
        }

        return values;
    }

    private static string? ExtractValue(string[] args, string flag)
    {
        var index = Array.IndexOf(args, flag);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static int? ParseOptionalInt(string? value) =>
        int.TryParse(value, out var parsed) ? parsed : null;

    /// <summary>Banco do serviço + gerador com a MESMA chave usada pelo host.</summary>
    private sealed class CredentialWorkspace : IAsyncDisposable
    {
        public required SqliteDatabase Database { get; init; }
        public required SqliteTokenStore Store { get; init; }
        public required TokenGenerator Generator { get; init; }

        public static async Task<CredentialWorkspace> OpenAsync()
        {
            var databasePath = await AlmaDatabaseLocator.ResolveAsync();
            var database = new SqliteDatabase(databasePath);
            await new SchemaInitializer(database).InitializeAsync();

            var store = new SqliteTokenStore(database);
            var generator = new TokenGenerator(ResolveSigningKey(), TokenExpirationHours());

            return new CredentialWorkspace
            {
                Database = database,
                Store = store,
                Generator = generator,
            };
        }

        /// <summary>Config explícita → cofre DPAPI → derivação local (mesma lógica do host).</summary>
        private static byte[] ResolveSigningKey()
        {
            var fromConfig = Environment.GetEnvironmentVariable("ALMA_SIGNING_KEY_BASE64");
            if (!string.IsNullOrWhiteSpace(fromConfig))
            {
                return Convert.FromBase64String(fromConfig);
            }

            var fromVault = SigningKeyProtector.LoadBase64();
            if (!string.IsNullOrWhiteSpace(fromVault))
            {
                return Convert.FromBase64String(fromVault);
            }

            return TokenGenerator.DeriveLocalMachineSigningKey();
        }

        private static int TokenExpirationHours()
        {
            var configured = Environment.GetEnvironmentVariable("ALMA_TOKEN_EXPIRATION_HOURS");
            return int.TryParse(configured, out var hours) && hours > 0 ? hours : 8760;
        }

        public async ValueTask DisposeAsync()
        {
            await Task.CompletedTask;
        }
    }
}
