using System.Text.Json;
using System.Text.Json.Serialization;
using Payments.Domain.Abstractions;

namespace Payments.Infrastructure.EventStore;

internal static class EventSerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Serialize(IDomainEvent @event) => JsonSerializer.Serialize(@event, @event.GetType(), Options);

    public static IDomainEvent Deserialize(string eventType, string json) =>
        (IDomainEvent)(JsonSerializer.Deserialize(json, EventTypeRegistry.TypeOf(eventType), Options)
            ?? throw new InvalidOperationException($"Evento {eventType} vazio."));
}
