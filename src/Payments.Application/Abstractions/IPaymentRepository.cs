using Payments.Domain.Payments;

namespace Payments.Application.Abstractions;

public interface IPaymentRepository
{
    Task<Payment> GetAsync(Guid paymentId, CancellationToken cancellationToken);
    Task SaveAsync(Payment payment, CancellationToken cancellationToken);
}
