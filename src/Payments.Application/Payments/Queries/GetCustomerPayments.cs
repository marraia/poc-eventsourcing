using Payments.Application.Abstractions;
using Payments.Application.Payments.History;

namespace Payments.Application.Payments.Queries;

public sealed class GetCustomerPaymentsHandler(IEventStore eventStore)
{
    public async Task<IReadOnlyList<PaymentResponse>> HandleAsync(
        Guid customerId, bool includeDeleted, CancellationToken cancellationToken)
    {
        var events = await eventStore.ReadByCustomerAsync(customerId, cancellationToken);

        return events
            .GroupBy(e => e.StreamId)
            .Select(stream => PaymentTimeline.From(stream.ToList()).Current)
            .Where(p => includeDeleted || !p.IsDeleted)
            .OrderByDescending(p => p.Details.PaymentDate)
            .Select(PaymentResponse.From)
            .ToList();
    }
}
