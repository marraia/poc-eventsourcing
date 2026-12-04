using Payments.Domain.Abstractions;

namespace Payments.Domain.Payments.Events;

// Eventos guardam tipos primitivos (não value objects) para manter o contrato de
// serialização estável ao longo do tempo. Quem/quando ficam nos metadados do envelope.

public sealed record PaymentRegistered(
    Guid PaymentId,
    Guid CustomerId,
    decimal Amount,
    string Currency,
    DateOnly PaymentDate,
    PaymentMethod Method,
    string? Description) : IDomainEvent;

/// <summary>O cliente corrigiu dados de um pagamento já registrado. Carrega os novos valores.</summary>
public sealed record PaymentAmended(
    Guid PaymentId,
    decimal Amount,
    string Currency,
    DateOnly PaymentDate,
    PaymentMethod Method,
    string? Description,
    string? Reason) : IDomainEvent;

/// <summary>Exclusão lógica: o pagamento some das consultas, mas o histórico permanece.</summary>
public sealed record PaymentDeleted(Guid PaymentId, string Reason) : IDomainEvent;

public sealed record PaymentRestored(Guid PaymentId, string? Reason) : IDomainEvent;
