using Payments.Application.Abstractions;

namespace Payments.Application.Payments.Queries;

/// <summary>Evento exatamente como está no event store. <c>Data</c> é <c>object</c> para serializar o tipo concreto.</summary>
public sealed record RawEventResponse(
    Guid EventId,
    Guid StreamId,
    int Version,
    string EventType,
    object Data,
    EventMetadata Metadata);

/// <summary>Visão "por baixo do capô": os eventos crus de um stream, para estudo e depuração.</summary>
public sealed class GetPaymentEventsHandler(IEventStore eventStore)
{
    public async Task<IReadOnlyList<RawEventResponse>> HandleAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        var events = await eventStore.ReadStreamAsync(paymentId, cancellationToken);
        if (events.Count == 0)
            throw new NotFoundException($"Pagamento {paymentId} não encontrado.");

        return events
            .Select(e => new RawEventResponse(e.EventId, e.StreamId, e.Version, e.EventType, e.Data, e.Metadata))
            .ToList();
    }
}
