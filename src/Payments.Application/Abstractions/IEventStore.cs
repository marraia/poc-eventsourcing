using Payments.Domain.Abstractions;

namespace Payments.Application.Abstractions;

public sealed record EventMetadata(DateTimeOffset OccurredAt, string PerformedBy, string CorrelationId);

/// <summary>Evento como está gravado: envelope (stream, versão, metadados) + payload de domínio.</summary>
public sealed record StoredEvent(
    Guid EventId,
    Guid StreamId,
    Guid CustomerId,
    int Version,
    string EventType,
    IDomainEvent Data,
    EventMetadata Metadata);

public interface IEventStore
{
    /// <summary>
    /// Anexa eventos ao stream. Falha com <see cref="ConcurrencyException"/> se a versão atual
    /// do stream for diferente de <paramref name="expectedVersion"/>.
    /// </summary>
    Task AppendAsync(
        Guid streamId,
        Guid customerId,
        int expectedVersion,
        IReadOnlyList<IDomainEvent> events,
        EventMetadata metadata,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<StoredEvent>> ReadStreamAsync(Guid streamId, CancellationToken cancellationToken);

    /// <summary>Todos os eventos de todos os pagamentos de um cliente, ordenados por stream e versão.</summary>
    Task<IReadOnlyList<StoredEvent>> ReadByCustomerAsync(Guid customerId, CancellationToken cancellationToken);
}
