using Payments.Application.Abstractions;

namespace Payments.Application.Payments.Commands;

public sealed record RestorePaymentCommand(Guid PaymentId, int? ExpectedVersion, string? Reason);

public sealed class RestorePaymentHandler(IPaymentRepository repository)
{
    public async Task<PaymentCommandResult> HandleAsync(RestorePaymentCommand command, CancellationToken cancellationToken)
    {
        var payment = await repository.GetAsync(command.PaymentId, cancellationToken);
        VersionGuard.EnsureExpectedVersion(payment, command.ExpectedVersion);

        payment.Restore(command.Reason);
        await repository.SaveAsync(payment, cancellationToken);

        return new PaymentCommandResult(payment.Id, payment.Version);
    }
}
