using Payments.Application.Abstractions;

namespace Payments.Application.Payments.Commands;

public sealed record DeletePaymentCommand(Guid PaymentId, int? ExpectedVersion, string Reason);

public sealed class DeletePaymentHandler(IPaymentRepository repository)
{
    public async Task<PaymentCommandResult> HandleAsync(DeletePaymentCommand command, CancellationToken cancellationToken)
    {
        var payment = await repository.GetAsync(command.PaymentId, cancellationToken);
        VersionGuard.EnsureExpectedVersion(payment, command.ExpectedVersion);

        payment.Delete(command.Reason);
        await repository.SaveAsync(payment, cancellationToken);

        return new PaymentCommandResult(payment.Id, payment.Version);
    }
}
