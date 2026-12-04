using Payments.Application.Abstractions;
using Payments.Application.Payments.History;

namespace Payments.Application.Payments.Queries;

/// <summary>
/// Estado atual: vem da tabela payments (sempre atualizada). Se a linha não existe mais (excluída),
/// o último estado vem do event store. Com <c>atVersion</c>, o estado numa versão passada (viagem no tempo).
/// </summary>
public sealed class GetPaymentHandler(IPaymentQueries queries, IEventStore eventStore)
{
    public async Task<PaymentResponse> HandleAsync(Guid paymentId, int? atVersion, CancellationToken cancellationToken)
    {
        if (atVersion is { } version)
        {
            var timeline = await PaymentTimelineLoader.LoadAsync(eventStore, paymentId, cancellationToken);
            return PaymentResponse.From(timeline.AtVersion(version));
        }

        var current = await queries.GetCurrentAsync(paymentId, cancellationToken);
        if (current is not null)
            return current;

        // Não está em payments: só pode ter sido excluído. O que ele era está no event store.
        var history = await PaymentTimelineLoader.LoadAsync(eventStore, paymentId, cancellationToken);
        return PaymentResponse.From(history.Current);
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
