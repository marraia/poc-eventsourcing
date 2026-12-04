using Payments.Application.Abstractions;
using Payments.Application.Payments.History;

namespace Payments.Application.Payments.Queries;

public sealed record PaymentHistoryResponse(
    Guid PaymentId,
    Guid CustomerId,
    int CurrentVersion,
    bool IsDeleted,
    IReadOnlyList<HistoryEntry> Entries);

public sealed class GetPaymentHistoryHandler(IEventStore eventStore)
{
    public async Task<PaymentHistoryResponse> HandleAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        var timeline = await PaymentTimelineLoader.LoadAsync(eventStore, paymentId, cancellationToken);
        var current = timeline.Current;

        return new PaymentHistoryResponse(
            current.PaymentId, current.CustomerId, current.Version, current.IsDeleted, timeline.Entries());
    }
}
