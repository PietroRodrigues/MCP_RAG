using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;
using RAG.Memory;

namespace RAG.Application.UseCases;

/// <summary>Comando de gravação de conhecimento submetido ao pipeline de memória.</summary>
public sealed record SaveMemoryCommand(
    string Content,
    MemoryCategory? Category,
    Provenance Provenance,
    double Importance = 0.5,
    double? Confidence = null,
    string Actor = "agente");

/// <summary>
/// Caso de uso de gravação: valida o comando e delega ao pipeline de evolução da memória,
/// que classifica, avalia confiança, detecta duplicidade e decide o estado final.
/// </summary>
public sealed class SaveMemoryUseCase
{
    private readonly MemoryPipeline _pipeline;

    public SaveMemoryUseCase(MemoryPipeline pipeline) =>
        _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));

    public Task<MemoryProcessingOutcome> ExecuteAsync(
        SaveMemoryCommand command,
        ProjectScope scope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.Actor);

        return _pipeline.ProcessAsync(
            new MemoryDraft(command.Content, command.Category, command.Provenance, command.Importance, command.Confidence, command.Actor),
            scope,
            cancellationToken);
    }
}
