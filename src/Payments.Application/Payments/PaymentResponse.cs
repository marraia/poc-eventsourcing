using Payments.Domain.Payments;

namespace Payments.Application.Payments;

public sealed record PaymentResponse(
    Guid PaymentId,
    Guid CustomerId,
    int Version,
    decimal Amount,
    string Currency,
    DateOnly PaymentDate,
    PaymentMethod Method,
    string? Description,
    bool IsDeleted)
{
    public static PaymentResponse From(PaymentSnapshot s) => new(
        s.PaymentId, s.CustomerId, s.Version,
        s.Details.Amount, s.Details.Currency, s.Details.PaymentDate, s.Details.Method, s.Details.Description,
        s.IsDeleted);
}

public sealed record PaymentCommandResult(Guid PaymentId, int Version);
