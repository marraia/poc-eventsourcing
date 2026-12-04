using Payments.Domain.Payments;

namespace Payments.Application.Abstractions;

/// <summary>
/// Carrega o agregado pelo event store e salva, numa única transação, o evento e a mudança
/// na tabela payments (INSERT, UPDATE ou DELETE físico).
/// </summary>
public interface IPaymentRepository
{
    /// <summary>
    /// Antes de carregar, registra no histórico qualquer alteração feita na tabela payments fora da API,
    /// para que a decisão seja tomada sobre o estado real.
    /// </summary>
    Task<Payment> GetAsync(Guid paymentId, CancellationToken cancellationToken);

    Task SaveAsync(Payment payment, CancellationToken cancellationToken);
}
