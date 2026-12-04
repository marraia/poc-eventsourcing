using Payments.Application.Abstractions;
using Payments.Domain.Payments;

namespace Payments.Infrastructure.Persistence;

internal sealed class EventSourcedPaymentRepository(
    IEventStore eventStore,
    IRequestContext requestContext,
    TimeProvider timeProvider) : IPaymentRepository
{
    public async Task<Payment> GetAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        var events = await eventStore.ReadStreamAsync(paymentId, cancellationToken);

        return events.Count == 0
            ? throw new NotFoundException($"Pagamento {paymentId} não encontrado.")
            : Payment.FromHistory(events.Select(e => e.Data));
    }

    public async Task SaveAsync(Payment payment, CancellationToken cancellationToken)
    {
        var metadata = new EventMetadata(
            timeProvider.GetUtcNow(),
            requestContext.UserId,
            requestContext.CorrelationId);

        await eventStore.AppendAsync(
            payment.Id,
            payment.CustomerId,
            payment.PersistedVersion,
            payment.UncommittedEvents,
            metadata,
            cancellationToken);

        payment.MarkEventsAsCommitted();
    }
}
