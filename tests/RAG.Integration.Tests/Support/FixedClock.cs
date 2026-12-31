using RAG.Domain.Contracts;

namespace RAG.Integration.Tests.Support;

/// <summary>Relógio determinístico para tornar os testes reprodutíveis.</summary>
internal sealed class FixedClock : IClock
{
    public FixedClock(DateTimeOffset utcNow) => UtcNow = utcNow;

    public DateTimeOffset UtcNow { get; private set; }

    public void Advance(TimeSpan delta) => UtcNow = UtcNow.Add(delta);
}
