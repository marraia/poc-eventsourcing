using Payments.Application.Abstractions;
using Payments.Application.Payments;
using Payments.Domain.Abstractions;
using Payments.Domain.Payments;

namespace Payments.Tests.Application;

internal sealed class InMemoryEventStore : IEventStore
{
    private readonly List<StoredEvent> _events = [];

    public Task AppendAsync(Guid streamId, Guid customerId, int expectedVersion, IReadOnlyList<IDomainEvent> events,
        EventMetadata metadata, CancellationToken cancellationToken)
    {
        var current = _events.Count(e => e.StreamId == streamId);
        if (current != expectedVersion)
            throw new ConcurrencyException($"esperado {expectedVersion}, atual {current}");

        _events.AddRange(events.Select((e, i) => new StoredEvent(
            Guid.NewGuid(), streamId, customerId, expectedVersion + i + 1, e.GetType().Name, e, metadata)));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<StoredEvent>> ReadStreamAsync(Guid streamId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StoredEvent>>(_events.Where(e => e.StreamId == streamId).ToList());

    public Task<IReadOnlyList<StoredEvent>> ReadByCustomerAsync(Guid customerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StoredEvent>>(_events.Where(e => e.CustomerId == customerId).ToList());
}

/// <summary>Simula a tabela payments: estado atual dos streams ativos (excluídos não aparecem).</summary>
internal sealed class InMemoryPaymentQueries(InMemoryEventStore store) : IPaymentQueries
{
    public async Task<PaymentResponse?> GetCurrentAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        var events = await store.ReadStreamAsync(paymentId, cancellationToken);
        if (events.Count == 0)
            return null;
        var snapshot = Payment.FromHistory(events.Select(e => e.Data)).ToSnapshot();
        return snapshot.IsDeleted ? null : PaymentResponse.From(snapshot);
    }

    public async Task<IReadOnlyList<PaymentResponse>> ListByCustomerAsync(Guid customerId, CancellationToken cancellationToken) =>
        (await Snapshots(customerId, cancellationToken)).Where(s => !s.IsDeleted).Select(PaymentResponse.From).ToList();

    public async Task<IReadOnlyList<Guid>> ListDeletedIdsAsync(Guid customerId, CancellationToken cancellationToken) =>
        (await Snapshots(customerId, cancellationToken)).Where(s => s.IsDeleted).Select(s => s.PaymentId).ToList();

    private async Task<IEnumerable<PaymentSnapshot>> Snapshots(Guid customerId, CancellationToken cancellationToken) =>
        (await store.ReadByCustomerAsync(customerId, cancellationToken))
            .GroupBy(e => e.StreamId)
            .Select(g => Payment.FromHistory(g.Select(e => e.Data)).ToSnapshot());
}

internal sealed class FakeRequestContext : IRequestContext
{
    public string UserId { get; set; } = "cliente-1";
    public string CorrelationId => "test";
}

internal sealed class FakeTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan by) => _now += by;
}
