using Alma.Contracts;
using RAG.Application.UseCases;
using RAG.Domain.Entities;
using RAG.Domain.ValueObjects;
using RAG.Infrastructure.Embeddings;
using RAG.Infrastructure.Identifiers;
using RAG.Infrastructure.Persistence;
using RAG.Infrastructure.Time;

namespace Alma.CLI;

/// <summary>
/// Administração local de fontes (doc, seções 12/21-Fase 4). Consome os casos de uso
/// criados na Fase 2.5 — operações sobre o MESMO banco do serviço (WAL permite escrita concorrente).
/// </summary>
public static class SourceCommands
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Uso: alma source <add|list|status|revoke|remove> [argumentos]");
            return 1;
        }

        var subcommand = args[0].Trim().ToLowerInvariant();
        var rest = args.Skip(1).ToArray();

        await using var workspace = await SourceWorkspace.OpenAsync();

        return subcommand switch
        {
            "add" => await AddAsync(workspace, rest),
            "list" => List(workspace),
            "status" => Status(workspace, rest),
            "revoke" => await RevokeAsync(workspace, rest),
            "remove" => await RemoveAsync(workspace, rest),
            _ => Unknown(subcommand),
        };
    }

    private static async Task<int> AddAsync(SourceWorkspace workspace, string[] args)
    {
        var rootPath = args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal));
        var scopeIndex = Array.IndexOf(args, "--scope");
        var scopeName = scopeIndex >= 0 && scopeIndex + 1 < args.Length ? args[scopeIndex + 1] : null;

        if (string.IsNullOrWhiteSpace(rootPath) || string.IsNullOrWhiteSpace(scopeName))
        {
            Console.Error.WriteLine("Uso: alma source add \"<caminho>\" --scope <escopo>");
            return 1;
        }

        var scope = ProjectScope.Create(scopeName);
        var result = await workspace.AddSource.ExecuteAsync(rootPath, scope);

        Console.WriteLine($"Fonte registrada: {result.SourceId}");
        Console.WriteLine($"Raiz real:        {result.ResolvedRootPath}");
        if (result.RootWasSymbolicLink)
        {
            Console.WriteLine("Aviso: a raiz informada era um link simbólico; o caminho real foi persistido.");
        }
        Console.WriteLine("A ingestão em background processará a fonte no próximo ciclo.");
        return 0;
    }

    private static int List(SourceWorkspace workspace)
    {
        var sources = workspace.ListSources.ExecuteAsync(workspace.Scope).GetAwaiter().GetResult();

        if (sources.Count == 0)
        {
            Console.WriteLine($"Nenhuma fonte cadastrada no escopo '{workspace.Scope.Name}'.");
            return 0;
        }

        foreach (var source in sources)
        {
            var state = source.IsAuthorized ? "autorizada" : "REVOGADA";
            Console.WriteLine($"{source.Id} | {state,-9} | {source.Scope.Name,-20} | {source.RootPath}");
        }

        return 0;
    }

    private static int Status(SourceWorkspace workspace, string[] args)
    {
        var sourceId = ParseId(args);
        if (sourceId is null)
        {
            Console.Error.WriteLine("Uso: alma source status <sourceId>");
            return 1;
        }

        var source = workspace.SourceStore.FindAsync(sourceId.Value, workspace.Scope).GetAwaiter().GetResult();
        if (source is null)
        {
            Console.Error.WriteLine("Fonte não encontrada no escopo.");
            return 1;
        }

        Console.WriteLine($"Id:         {source.Id}");
        Console.WriteLine($"Escopo:     {source.Scope.Name}");
        Console.WriteLine($"Raiz:       {source.RootPath}");
        Console.WriteLine($"Estado:     {(source.IsAuthorized ? "autorizada" : "REVOGADA")}");
        Console.WriteLine($"Criada em:  {source.CreatedAt:O}");
        Console.WriteLine($"Autorizada: {source.AuthorizedAt?.ToString("O") ?? "—"}");
        return 0;
    }

    private static async Task<int> RevokeAsync(SourceWorkspace workspace, string[] args)
    {
        var sourceId = ParseId(args);
        if (sourceId is null)
        {
            Console.Error.WriteLine("Uso: alma source revoke <sourceId>");
            return 1;
        }

        var revoked = await workspace.RevokeSource.ExecuteAsync(sourceId.Value, workspace.Scope);
        Console.WriteLine(revoked ? "Fonte revogada; não alimentará mais a ingestão nem a consulta." : "Fonte não encontrada.");
        return revoked ? 0 : 1;
    }

    private static async Task<int> RemoveAsync(SourceWorkspace workspace, string[] args)
    {
        var sourceId = ParseId(args);
        if (sourceId is null)
        {
            Console.Error.WriteLine("Uso: alma source remove <sourceId>");
            return 1;
        }

        var removed = await workspace.RemoveSource.ExecuteAsync(sourceId.Value, workspace.Scope);
        if (removed)
        {
            Console.WriteLine("Fonte removida do cadastro. Documentos/fragmentos derivados deixam de aparecer na consulta (dados preservados no banco).");
        }
        else
        {
            Console.Error.WriteLine("Fonte não encontrada.");
        }

        return removed ? 0 : 1;
    }

    private static Guid? ParseId(string[] args)
    {
        var token = args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal));
        return Guid.TryParse(token, out var id) ? id : null;
    }

    private static int Unknown(string subcommand)
    {
        Console.Error.WriteLine($"Subcomando de fonte desconhecido: '{subcommand}'.");
        return 1;
    }

    /// <summary>Abre o banco compartilhado do serviço e constrói os casos de uso.</summary>
    private sealed class SourceWorkspace : IAsyncDisposable
    {
        public required SqliteDatabase Database { get; init; }
        public required ProjectScope Scope { get; init; }
        public required SqliteSourceStore SourceStore { get; init; }
        public required AddSourceUseCase AddSource { get; init; }
        public required RevokeSourceUseCase RevokeSource { get; init; }
        public required ListSourcesUseCase ListSources { get; init; }
        public required RemoveSourceUseCase RemoveSource { get; init; }

        public static async Task<SourceWorkspace> OpenAsync()
        {
            var databasePath = await AlmaDatabaseLocator.ResolveAsync();
            var database = new SqliteDatabase(databasePath);
            await new SchemaInitializer(database).InitializeAsync();

            var clock = new SystemClock();
            var sourceStore = new SqliteSourceStore(database);

            return new SourceWorkspace
            {
                Database = database,
                Scope = ResolveDefaultScope(sourceStore),
                SourceStore = sourceStore,
                AddSource = new AddSourceUseCase(sourceStore, clock),
                RevokeSource = new RevokeSourceUseCase(sourceStore),
                ListSources = new ListSourcesUseCase(sourceStore),
                RemoveSource = new RemoveSourceUseCase(sourceStore),
            };
        }

        private static ProjectScope ResolveDefaultScope(SqliteSourceStore sourceStore)
        {
            var scopes = sourceStore.ListScopesAsync().GetAwaiter().GetResult();
            return scopes.FirstOrDefault() ?? ProjectScope.Create("default");
        }

        public async ValueTask DisposeAsync()
        {
            await Task.CompletedTask;
        }
    }
}
