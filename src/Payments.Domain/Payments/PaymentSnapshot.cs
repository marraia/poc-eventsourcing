namespace Payments.Domain.Payments;

/// <summary>Fotografia imutável do estado de um pagamento numa determinada versão.</summary>
public sealed record PaymentSnapshot(
    Guid PaymentId,
    Guid CustomerId,
    int Version,
    PaymentDetails Details,
    bool IsDeleted);
