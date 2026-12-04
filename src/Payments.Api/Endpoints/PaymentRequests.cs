using Payments.Domain.Payments;

namespace Payments.Api.Endpoints;

public sealed record RegisterPaymentRequest(
    decimal Amount,
    string Currency,
    DateOnly PaymentDate,
    PaymentMethod Method,
    string? Description);

/// <param name="ExpectedVersion">Versão que o cliente estava vendo. Se informada, evita sobrescrever alterações de outra pessoa.</param>
public sealed record AmendPaymentRequest(
    decimal Amount,
    string Currency,
    DateOnly PaymentDate,
    PaymentMethod Method,
    string? Description,
    string? Reason,
    int? ExpectedVersion);

public sealed record DeletePaymentRequest(string Reason, int? ExpectedVersion);

public sealed record RestorePaymentRequest(string? Reason, int? ExpectedVersion);
