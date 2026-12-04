using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Payments.Infrastructure.EventStore;

/// <summary>Formato do evento no MongoDB: um documento por evento, nunca atualizado nem removido.</summary>
internal sealed class EventDocument
{
    [BsonId] public Guid EventId { get; init; }
    [BsonElement("streamId")] public Guid StreamId { get; init; }
    [BsonElement("streamType")] public string StreamType { get; init; } = "payment";
    [BsonElement("version")] public int Version { get; init; }
    [BsonElement("eventType")] public string EventType { get; init; } = null!;
    [BsonElement("customerId")] public Guid CustomerId { get; init; }
    [BsonElement("data")] public BsonDocument Data { get; init; } = null!;
    [BsonElement("metadata")] public EventMetadataDocument Metadata { get; init; } = null!;
}

internal sealed class EventMetadataDocument
{
    [BsonElement("occurredAt")] public DateTime OccurredAt { get; init; }
    [BsonElement("performedBy")] public string PerformedBy { get; init; } = null!;
    [BsonElement("correlationId")] public string CorrelationId { get; init; } = null!;
}
