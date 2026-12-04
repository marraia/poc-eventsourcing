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

// ---------------------------------------------------------------------------------------------
// Fatos que aconteceram FORA da API. Não passam pelas regras de negócio: apenas registram,
// no histórico, algo que já é verdade na tabela payments. Não têm motivo (o banco não sabe o porquê).
// ---------------------------------------------------------------------------------------------

/// <summary>Carga inicial: o pagamento já existia na tabela payments antes do event store.</summary>
public sealed record PaymentImported(
    Guid PaymentId,
    Guid CustomerId,
    decimal Amount,
    string Currency,
    DateOnly PaymentDate,
    PaymentMethod Method,
    string? Description) : IDomainEvent;

/// <summary>Um processo legado incluiu o pagamento direto na tabela payments.</summary>
public sealed record PaymentRegisteredOutsideApi(
    Guid PaymentId,
    Guid CustomerId,
    decimal Amount,
    string Currency,
    DateOnly PaymentDate,
    PaymentMethod Method,
    string? Description) : IDomainEvent;

/// <summary>Um processo legado alterou a linha direto na tabela payments. Carrega os valores encontrados.</summary>
public sealed record PaymentChangedOutsideApi(
    Guid PaymentId,
    decimal Amount,
    string Currency,
    DateOnly PaymentDate,
    PaymentMethod Method,
    string? Description) : IDomainEvent;

/// <summary>Um processo legado apagou a linha direto da tabela payments.</summary>
public sealed record PaymentDeletedOutsideApi(Guid PaymentId) : IDomainEvent;
