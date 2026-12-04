namespace Payments.Domain.Abstractions;

/// <summary>
/// Fato de negócio que já aconteceu. Eventos são imutáveis e nunca são apagados do event store.
/// </summary>
public interface IDomainEvent;
