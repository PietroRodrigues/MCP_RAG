using RAG.Domain.Contracts;

namespace RAG.Infrastructure.Time;

/// <summary>Implementação padrão de relógio, baseada no horário UTC do sistema.</summary>
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
