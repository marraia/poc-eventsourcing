using Payments.Application.Payments;

namespace Payments.Application.Abstractions;

/// <summary>Leituras do estado atual direto da tabela payments (sempre atualizada).</summary>
public interface IPaymentQueries
{
    /// <summary>Linha atual em payments; null se não existe (nunca existiu ou foi excluída).</summary>
    Task<PaymentResponse?> GetCurrentAsync(Guid paymentId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PaymentResponse>> ListByCustomerAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>Pagamentos do cliente cujo stream está excluído (a linha não existe mais em payments).</summary>
    Task<IReadOnlyList<Guid>> ListDeletedIdsAsync(Guid customerId, CancellationToken cancellationToken);
}
