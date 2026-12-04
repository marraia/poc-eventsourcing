using Payments.Application.Abstractions;
using Payments.Domain.Payments;

namespace Payments.Application.Payments.Queries;

public sealed record PaymentComparisonResponse(
    Guid PaymentId,
    int FromVersion,
    int ToVersion,
    PaymentResponse From,
    PaymentResponse To,
    IReadOnlyList<FieldChange> Changes);

/// <summary>Diff entre duas versões quaisquer (não precisam ser consecutivas).</summary>
public sealed class ComparePaymentVersionsHandler(IEventStore eventStore)
{
    public async Task<PaymentComparisonResponse> HandleAsync(
        Guid paymentId, int fromVersion, int? toVersion, CancellationToken cancellationToken)
    {
        var timeline = await PaymentTimelineLoader.LoadAsync(eventStore, paymentId, cancellationToken);

        var from = timeline.AtVersion(fromVersion);
        var to = toVersion is { } v ? timeline.AtVersion(v) : timeline.Current;

        return new PaymentComparisonResponse(
            paymentId, from.Version, to.Version,
            PaymentResponse.From(from), PaymentResponse.From(to),
            PaymentComparer.Compare(from, to));
    }
}
