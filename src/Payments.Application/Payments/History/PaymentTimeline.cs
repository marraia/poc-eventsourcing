using Payments.Application.Abstractions;
using Payments.Domain.Payments;
using Payments.Domain.Payments.Events;

namespace Payments.Application.Payments.History;

public enum ChangeType { Registered, Amended, Deleted, Restored, Imported }

/// <summary>
/// Uma linha do histórico: o que mudou, quando, por quem e por quê.
/// <c>Source</c> diz a origem: "api", "import" (carga inicial) ou "legacy" (alterado fora do sistema).
/// </summary>
public sealed record HistoryEntry(
    Guid PaymentId,
    int Version,
    ChangeType ChangeType,
    string Source,
    DateTimeOffset OccurredAt,
    string PerformedBy,
    string? Reason,
    IReadOnlyList<FieldChange> Changes);

/// <summary>
/// Linha do tempo de um pagamento, construída reproduzindo os eventos do stream.
/// Cada versão tem seu estado completo e o diff em relação à versão anterior.
/// </summary>
public sealed class PaymentTimeline
{
    private readonly IReadOnlyList<StoredEvent> _events;
    private readonly IReadOnlyList<PaymentSnapshot> _versions;

    private PaymentTimeline(IReadOnlyList<StoredEvent> events)
    {
        _events = events;
        _versions = Payment.ReplayVersions(events.Select(e => e.Data));
    }

    public static PaymentTimeline From(IReadOnlyList<StoredEvent> streamEvents)
    {
        if (streamEvents.Count == 0)
            throw new ArgumentException("O stream não possui eventos.", nameof(streamEvents));

        return new PaymentTimeline(streamEvents.OrderBy(e => e.Version).ToList());
    }

    public PaymentSnapshot Current => _versions[^1];

    public PaymentSnapshot AtVersion(int version)
    {
        if (version < 1 || version > _versions.Count)
            throw new NotFoundException(
                $"A versão {version} não existe para o pagamento {Current.PaymentId}. Versões disponíveis: 1 a {_versions.Count}.");

        return _versions[version - 1];
    }

    public IReadOnlyList<HistoryEntry> Entries() =>
        _events.Select((stored, index) => new HistoryEntry(
            Current.PaymentId,
            stored.Version,
            ToChangeType(stored),
            stored.Metadata.Source,
            stored.Metadata.OccurredAt,
            stored.Metadata.PerformedBy,
            ReasonOf(stored),
            PaymentComparer.Compare(index == 0 ? null : _versions[index - 1], _versions[index])))
        .ToList();

    private static ChangeType ToChangeType(StoredEvent stored) => stored.Data switch
    {
        PaymentRegistered or PaymentRegisteredOutsideApi => ChangeType.Registered,
        PaymentAmended or PaymentChangedOutsideApi => ChangeType.Amended,
        PaymentDeleted or PaymentDeletedOutsideApi => ChangeType.Deleted,
        PaymentRestored => ChangeType.Restored,
        PaymentImported => ChangeType.Imported,
        _ => throw new InvalidOperationException($"Evento desconhecido: {stored.EventType}")
    };

    private static string? ReasonOf(StoredEvent stored) => stored.Data switch
    {
        PaymentAmended e => e.Reason,
        PaymentDeleted e => e.Reason,
        PaymentRestored e => e.Reason,
        _ => null
    };
}
