using RAG.Domain.Enums;
using RAG.Domain.Exceptions;
using RAG.Domain.ValueObjects;

namespace RAG.Domain.Entities;

/// <summary>
/// Conhecimento persistente do usuário. Entidade imutável: alterações produzem nova instância,
/// preservando histórico e permitindo reversão (seção 5 do ArquiteturaBase).
/// </summary>
public sealed class Memory
{
    private const int MaxContentLength = 20_000;

    private static readonly IReadOnlyDictionary<MemoryStatus, MemoryStatus[]> AllowedTransitions =
        new Dictionary<MemoryStatus, MemoryStatus[]>
        {
            [MemoryStatus.Candidate] = [MemoryStatus.Classified, MemoryStatus.Discarded],
            [MemoryStatus.Classified] =
                [MemoryStatus.Consolidated, MemoryStatus.PendingReview, MemoryStatus.Active, MemoryStatus.Discarded],
            [MemoryStatus.Consolidated] =
                [MemoryStatus.Active, MemoryStatus.PendingReview, MemoryStatus.Superseded, MemoryStatus.Discarded],
            [MemoryStatus.PendingReview] = [MemoryStatus.Active, MemoryStatus.Superseded, MemoryStatus.Discarded],
            [MemoryStatus.Active] = [MemoryStatus.Superseded, MemoryStatus.Discarded],
            [MemoryStatus.Superseded] = [],
            [MemoryStatus.Discarded] = [],
        };

    private Memory(
        Guid id,
        MemoryCategory category,
        string content,
        ProjectScope scope,
        double confidence,
        double importance,
        MemoryStatus status,
        Provenance provenance,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        Guid? supersedesId,
        int version)
    {
        Id = id;
        Category = category;
        Content = content;
        Scope = scope;
        Confidence = confidence;
        Importance = importance;
        Status = status;
        Provenance = provenance;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        SupersedesId = supersedesId;
        Version = version;
    }

    public Guid Id { get; }

    public MemoryCategory Category { get; }

    public string Content { get; }

    public ProjectScope Scope { get; }

    /// <summary>Confiança entre 0 e 1; informação de baixa confiança não sobrescreve conhecimento vigente.</summary>
    public double Confidence { get; }

    /// <summary>Importância entre 0 e 1, usada no ranking de recuperação.</summary>
    public double Importance { get; }

    public MemoryStatus Status { get; }

    public Provenance Provenance { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; }

    /// <summary>Identificador da memória substituída por esta, quando aplicável.</summary>
    public Guid? SupersedesId { get; }

    /// <summary>Versão sequencial do registro; incrementada a cada atualização de conteúdo.</summary>
    public int Version { get; }

    /// <summary>Cria uma memória validada no estado informado (padrão: <see cref="MemoryStatus.Candidate"/>).</summary>
    public static Memory Create(
        Guid id,
        MemoryCategory category,
        string content,
        ProjectScope scope,
        Provenance provenance,
        double confidence,
        double importance,
        DateTimeOffset utcNow,
        MemoryStatus status = MemoryStatus.Candidate,
        Guid? supersedesId = null)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleException("Memória exige identificador.");
        }

        ArgumentNullException.ThrowIfNull(scope);
        ValidateContent(content);
        ValidateScore(confidence, nameof(confidence));
        ValidateScore(importance, nameof(importance));

        if (supersedesId == id)
        {
            throw new DomainRuleException("Uma memória não pode substituir a si mesma.");
        }

        return new Memory(
            id,
            category,
            content.Trim(),
            scope,
            confidence,
            importance,
            status,
            provenance,
            utcNow,
            utcNow,
            supersedesId,
            version: 1);
    }

    /// <summary>
    /// Reconstitui uma memória persistida. Uso restrito à camada de persistência, que já possui
    /// o registro íntegro (identidade, estado, carimbos e versão).
    /// </summary>
    public static Memory Restore(
        Guid id,
        MemoryCategory category,
        string content,
        ProjectScope scope,
        double confidence,
        double importance,
        MemoryStatus status,
        Provenance provenance,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        Guid? supersedesId,
        int version)
    {
        if (version < 1)
        {
            throw new DomainRuleException("Versão da memória deve ser maior que zero.");
        }

        return new Memory(
            id,
            category,
            content,
            scope,
            confidence,
            importance,
            status,
            provenance,
            createdAt,
            updatedAt,
            supersedesId,
            version);
    }

    /// <summary>Indica se a transição de estado é permitida pelo ciclo de vida.</summary>
    public bool CanTransitionTo(MemoryStatus target) =>
        AllowedTransitions.TryGetValue(Status, out var targets) && Array.IndexOf(targets, target) >= 0;

    /// <summary>Avança o estado da memória, validando a transição e atualizando o carimbo de tempo.</summary>
    public Memory TransitionTo(MemoryStatus target, DateTimeOffset utcNow)
    {
        if (!CanTransitionTo(target))
        {
            throw new DomainRuleException($"Transição de estado inválida: {Status} para {target}.");
        }

        return new Memory(
            Id,
            Category,
            Content,
            Scope,
            Confidence,
            Importance,
            target,
            Provenance,
            CreatedAt,
            utcNow,
            SupersedesId,
            Version);
    }

    /// <summary>Atualiza conteúdo e confiança, incrementando a versão e preservando o estado atual.</summary>
    public Memory UpdateContent(string content, double confidence, DateTimeOffset utcNow)
    {
        ValidateContent(content);
        ValidateScore(confidence, nameof(confidence));

        return new Memory(
            Id,
            Category,
            content.Trim(),
            Scope,
            confidence,
            Importance,
            Status,
            Provenance,
            CreatedAt,
            utcNow,
            SupersedesId,
            Version + 1);
    }

    private static void ValidateContent(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new DomainRuleException("Memória exige conteúdo não vazio.");
        }

        if (content.Length > MaxContentLength)
        {
            throw new DomainRuleException($"Conteúdo da memória excede {MaxContentLength} caracteres.");
        }
    }

    private static void ValidateScore(double value, string parameterName)
    {
        if (double.IsNaN(value) || value is < 0.0 or > 1.0)
        {
            throw new DomainRuleException($"{parameterName} deve estar entre 0 e 1.");
        }
    }
}
