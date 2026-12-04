using Payments.Application.Abstractions;
using Payments.Application.Payments.History;

namespace Payments.Application.Payments.Queries;

/// <summary>Estado atual ou, se <c>atVersion</c> for informado, o estado naquela versão (viagem no tempo).</summary>
public sealed class GetPaymentHandler(IEventStore eventStore)
{
    public async Task<PaymentResponse> HandleAsync(Guid paymentId, int? atVersion, CancellationToken cancellationToken)
    {
        var timeline = await PaymentTimelineLoader.LoadAsync(eventStore, paymentId, cancellationToken);
        var snapshot = atVersion is { } version ? timeline.AtVersion(version) : timeline.Current;
        return PaymentResponse.From(snapshot);
    }
}

internal static class PaymentTimelineLoader
{
    public static async Task<PaymentTimeline> LoadAsync(IEventStore eventStore, Guid paymentId, CancellationToken cancellationToken)
    {
        var events = await eventStore.ReadStreamAsync(paymentId, cancellationToken);
        return events.Count == 0
            ? throw new NotFoundException($"Pagamento {paymentId} não encontrado.")
            : PaymentTimeline.From(events);
    }
}
