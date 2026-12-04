using Payments.Application.Abstractions;
using Payments.Domain.Payments;

namespace Payments.Application.Payments;

internal static class VersionGuard
{
    /// <summary>
    /// Se o cliente informou a versão que estava vendo, garante que ninguém alterou o pagamento desde então.
    /// </summary>
    public static void EnsureExpectedVersion(Payment payment, int? expectedVersion)
    {
        if (expectedVersion is { } expected && expected != payment.Version)
            throw new ConcurrencyException(
                $"O pagamento {payment.Id} está na versão {payment.Version}, mas a versão esperada era {expected}. " +
                "Recarregue os dados e tente novamente.");
    }
}
