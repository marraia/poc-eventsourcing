using Payments.Application.Abstractions;
using Payments.Application.Payments.History;

namespace Payments.Application.Payments.Queries;

/// <summary>Pagamento excluído, reconstruído do event store, com quem excluiu, quando e por quê.</summary>
public sealed record DeletedPaymentResponse(
    PaymentResponse Payment,
    DateTimeOffset DeletedAt,
    string DeletedBy,
    string? Reason,
    string Source);

/// <summary>
/// Excluídos de um cliente. A linha foi apagada fisicamente de payments: a única fonte é o event store.
/// É daqui que o usuário escolhe o que restaurar.
/// </summary>
public sealed class GetDeletedPaymentsHandler(IPaymentQueries queries, IEventStore eventStore)
{
    public Task<IReadOnlyList<DeletedPaymentResponse>> HandleAsync(Guid customerId, CancellationToken cancellationToken) =>
        DeletedPayments.LoadAsync(queries, eventStore, customerId, cancellationToken);
}

internal static class DeletedPayments
{
    public static async Task<IReadOnlyList<DeletedPaymentResponse>> LoadAsync(
        IPaymentQueries queries, IEventStore eventStore, Guid customerId, CancellationToken cancellationToken)
    {
        var deletedIds = (await queries.ListDeletedIdsAsync(customerId, cancellationToken)).ToHashSet();
        if (deletedIds.Count == 0)
            return [];

        var events = await eventStore.ReadByCustomerAsync(customerId, cancellationToken);

        return events
            .Where(e => deletedIds.Contains(e.StreamId))
            .GroupBy(e => e.StreamId)
            .Select(stream =>
            {
                var timeline = PaymentTimeline.From(stream.ToList());
                var deletion = timeline.Entries().Last(e => e.ChangeType == ChangeType.Deleted);
                return new DeletedPaymentResponse(
                    PaymentResponse.From(timeline.Current), deletion.OccurredAt, deletion.PerformedBy, deletion.Reason, deletion.Source);
            })
            .OrderByDescending(d => d.DeletedAt)
            .ToList();
    }
}
