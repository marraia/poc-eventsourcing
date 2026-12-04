using Payments.Domain.Abstractions;
using Payments.Domain.Payments.Events;

namespace Payments.Infrastructure.EventStore;

/// <summary>
/// Mapeia tipos CLR para nomes estáveis gravados no banco. Assim, renomear ou mover uma
/// classe não quebra a leitura de eventos antigos — basta manter o nome aqui.
/// </summary>
internal static class EventTypeRegistry
{
    private static readonly Dictionary<string, Type> TypesByName = new()
    {
        ["payment-registered"] = typeof(PaymentRegistered),
        ["payment-amended"] = typeof(PaymentAmended),
        ["payment-deleted"] = typeof(PaymentDeleted),
        ["payment-restored"] = typeof(PaymentRestored),
        ["payment-imported"] = typeof(PaymentImported),
        ["payment-registered-outside-api"] = typeof(PaymentRegisteredOutsideApi),
        ["payment-changed-outside-api"] = typeof(PaymentChangedOutsideApi),
        ["payment-deleted-outside-api"] = typeof(PaymentDeletedOutsideApi),
    };

    private static readonly Dictionary<Type, string> NamesByType =
        TypesByName.ToDictionary(pair => pair.Value, pair => pair.Key);

    public static string NameOf(IDomainEvent @event) =>
        NamesByType.TryGetValue(@event.GetType(), out var name)
            ? name
            : throw new InvalidOperationException($"Evento não registrado: {@event.GetType().Name}");

    public static Type TypeOf(string name) =>
        TypesByName.TryGetValue(name, out var type)
            ? type
            : throw new InvalidOperationException($"Tipo de evento desconhecido no event store: {name}");
}
