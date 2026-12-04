namespace Payments.Application.Abstractions;

public sealed class NotFoundException(string message) : Exception(message);

/// <summary>O stream foi alterado por outra operação desde que foi lido (concorrência otimista).</summary>
public sealed class ConcurrencyException(string message) : Exception(message);
