using Payments.Application.Abstractions;
using Payments.Domain.Payments;

namespace Payments.Application.Payments.Commands;

public sealed record AmendPaymentCommand(
    Guid PaymentId,
    int? ExpectedVersion,
    decimal Amount,
    string Currency,
    DateOnly PaymentDate,
    PaymentMethod Method,
    string? Description,
    string? Reason);

public sealed class AmendPaymentHandler(IPaymentRepository repository)
{
    public async Task<PaymentCommandResult> HandleAsync(AmendPaymentCommand command, CancellationToken cancellationToken)
    {
        var payment = await repository.GetAsync(command.PaymentId, cancellationToken);
        VersionGuard.EnsureExpectedVersion(payment, command.ExpectedVersion);

        var newDetails = PaymentDetails.Create(
            command.Amount, command.Currency, command.PaymentDate, command.Method, command.Description);

        payment.Amend(newDetails, command.Reason);
        await repository.SaveAsync(payment, cancellationToken);

        return new PaymentCommandResult(payment.Id, payment.Version);
    }
}
