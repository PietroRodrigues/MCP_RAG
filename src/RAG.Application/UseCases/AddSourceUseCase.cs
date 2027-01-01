using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.Exceptions;
using RAG.Domain.ValueObjects;

namespace RAG.Application.UseCases;

/// <summary>Resultado do registro de uma fonte local.</summary>
public sealed record AddSourceResult(Guid SourceId, string ResolvedRootPath, bool RootWasSymbolicLink);

/// <summary>
/// Registra uma fonte local autorizada para um escopo (doc, seção 12).
/// Uso administrativo LOCAL (CLI/aprovação explícita): nenhuma tool MCP expõe administração
/// de fontes, portanto nenhum Harness remoto pode cadastrar diretórios.
/// A raiz é resolvida (reparse points) e o caminho real é persistido para auditoria;
/// caminhos relativos usados pela ingestão continuam guardados por <c>SourcePathGuard</c>.
/// </summary>
public sealed class AddSourceUseCase
{
    private readonly ISourceStore _sourceStore;
    private readonly IClock _clock;

    public AddSourceUseCase(ISourceStore sourceStore, IClock clock)
    {
        _sourceStore = sourceStore ?? throw new ArgumentNullException(nameof(sourceStore));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<AddSourceResult> ExecuteAsync(
        string rootPath,
        ProjectScope scope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);

        string fullPath;
        var trimmed = rootPath.Trim();

        if (!Path.IsPathFullyQualified(trimmed))
        {
            throw new DomainRuleException("Caminho raiz da fonte deve ser absoluto.");
        }

        try
        {
            fullPath = Path.GetFullPath(trimmed);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new DomainRuleException($"Caminho raiz da fonte inválido: {exception.Message}");
        }

        if (!Directory.Exists(fullPath))
        {
            throw new DomainRuleException("Diretório raiz da fonte não existe.");
        }

        var rootWasSymbolicLink = false;

        if (TryResolveRoot(new DirectoryInfo(fullPath), out var linkTarget))
        {
            rootWasSymbolicLink = true;
            fullPath = Path.GetFullPath(linkTarget!.FullName);

            if (!Directory.Exists(fullPath))
            {
                throw new DomainRuleException("Destino do link simbólico da raiz não é um diretório válido.");
            }
        }

        var now = _clock.UtcNow;

        // O ato administrativo local é a aprovação explícita: a fonte já entra autorizada.
        // Desautorização posterior ocorre por RevokeSourceUseCase.
        var source = Source.Create(Guid.NewGuid(), fullPath, scope, now).Authorize(now);

        await _sourceStore.AddAsync(source, cancellationToken);

        return new AddSourceResult(source.Id, fullPath, rootWasSymbolicLink);
    }

    private static bool TryResolveRoot(DirectoryInfo directory, out FileSystemInfo? target)
    {
        target = null;

        try
        {
            target = directory.ResolveLinkTarget(returnFinalTarget: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        return target is not null;
    }
}
