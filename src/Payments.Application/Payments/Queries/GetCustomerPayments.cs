using Payments.Application.Abstractions;
using Payments.Application.Payments.History;

namespace Payments.Application.Payments.Queries;

/// <summary>
/// Pagamentos ativos: tabela payments (sempre atualizada).
/// Excluídos (opcional): a linha não existe mais em payments, então vêm só do event store.
/// </summary>
public sealed class GetCustomerPaymentsHandler(IPaymentQueries queries, IEventStore eventStore)
{
    public async Task<IReadOnlyList<PaymentResponse>> HandleAsync(
        Guid customerId, bool includeDeleted, CancellationToken cancellationToken)
    {
        var active = await queries.ListByCustomerAsync(customerId, cancellationToken);
        if (!includeDeleted)
            return active;

        var deleted = await DeletedPayments.LoadAsync(queries, eventStore, customerId, cancellationToken);

        return active
            .Concat(deleted.Select(d => d.Payment))
            .OrderByDescending(p => p.PaymentDate)
            .ToList();
    }
}
