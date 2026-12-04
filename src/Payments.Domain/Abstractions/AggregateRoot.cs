namespace Payments.Domain.Abstractions;

/// <summary>
/// Base para agregados event-sourced: o estado é sempre derivado dos eventos.
/// Comandos validam invariantes e chamam <see cref="Raise"/>; <see cref="When"/> apenas muta estado.
/// </summary>
public abstract class AggregateRoot
{
    private readonly List<IDomainEvent> _uncommittedEvents = [];

    public Guid Id { get; protected set; }

    /// <summary>Versão do último evento aplicado (0 = stream vazio).</summary>
    public int Version { get; private set; }

    /// <summary>Versão do stream no momento em que o agregado foi carregado.</summary>
    public int PersistedVersion => Version - _uncommittedEvents.Count;

    public IReadOnlyList<IDomainEvent> UncommittedEvents => _uncommittedEvents.AsReadOnly();

    public void MarkEventsAsCommitted() => _uncommittedEvents.Clear();

    protected void Raise(IDomainEvent @event)
    {
        Apply(@event);
        _uncommittedEvents.Add(@event);
    }

    protected void Apply(IDomainEvent @event)
    {
        When(@event);
        Version++;
    }

    /// <summary>Muta o estado a partir de um evento. Não deve conter regra de negócio nem validação.</summary>
    protected abstract void When(IDomainEvent @event);
}
