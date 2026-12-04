namespace Payments.Domain.Abstractions;

/// <summary>Violação de uma regra de negócio (invariante).</summary>
public sealed class DomainException(string message) : Exception(message);
