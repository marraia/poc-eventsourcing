using Payments.Application.Abstractions;
using Payments.Domain.Payments;

namespace Payments.Application.Payments.Commands;

public sealed record RegisterPaymentCommand(
    Guid CustomerId,
    decimal Amount,
    string Currency,
    DateOnly PaymentDate,
    PaymentMethod Method,
    string? Description);

public sealed class RegisterPaymentHandler(IPaymentRepository repository)
{
    public async Task<PaymentCommandResult> HandleAsync(RegisterPaymentCommand command, CancellationToken cancellationToken)
    {
        var details = PaymentDetails.Create(
            command.Amount, command.Currency, command.PaymentDate, command.Method, command.Description);

        var payment = Payment.Register(Guid.CreateVersion7(), command.CustomerId, details);
        await repository.SaveAsync(payment, cancellationToken);

        return new PaymentCommandResult(payment.Id, payment.Version);
    }
}
