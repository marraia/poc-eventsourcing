using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using Payments.Application.Abstractions;
using Payments.Domain.Abstractions;

namespace Payments.Infrastructure.EventStore;

/// <summary>
/// Event store append-only sobre MongoDB. A concorrência otimista é garantida pelo índice
/// único (streamId, version): duas gravações da mesma versão nunca coexistem.
/// </summary>
internal sealed class MongoEventStore(IMongoDatabase database, IOptions<MongoDbOptions> options) : IEventStore
{
    private const int DuplicateKeyErrorCode = 11000;

    private readonly IMongoCollection<EventDocument> _events =
        database.GetCollection<EventDocument>(options.Value.EventsCollection);

    public async Task AppendAsync(
        Guid streamId,
        Guid customerId,
        int expectedVersion,
        IReadOnlyList<IDomainEvent> events,
        EventMetadata metadata,
        CancellationToken cancellationToken)
    {
        if (events.Count == 0)
            return;

        var currentVersion = await GetStreamVersionAsync(streamId, cancellationToken);
        if (currentVersion != expectedVersion)
            throw StreamChanged(streamId, expectedVersion, currentVersion);

        var documents = events
            .Select((@event, index) => ToDocument(streamId, customerId, expectedVersion + index + 1, @event, metadata))
            .ToList();

        try
        {
            await _events.InsertManyAsync(documents, new InsertManyOptions { IsOrdered = true }, cancellationToken);
        }
        catch (MongoBulkWriteException ex) when (ex.WriteErrors.Any(e => e.Code == DuplicateKeyErrorCode))
        {
            // Outra requisição gravou a mesma versão entre a nossa leitura e a escrita.
            throw StreamChanged(streamId, expectedVersion, null);
        }
    }

    public async Task<IReadOnlyList<StoredEvent>> ReadStreamAsync(Guid streamId, CancellationToken cancellationToken)
    {
        var documents = await _events
            .Find(e => e.StreamId == streamId)
            .SortBy(e => e.Version)
            .ToListAsync(cancellationToken);

        return documents.Select(ToStoredEvent).ToList();
    }

    public async Task<IReadOnlyList<StoredEvent>> ReadByCustomerAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var documents = await _events
            .Find(e => e.CustomerId == customerId)
            .SortBy(e => e.StreamId)
            .ThenBy(e => e.Version)
            .ToListAsync(cancellationToken);

        return documents.Select(ToStoredEvent).ToList();
    }

    private async Task<int> GetStreamVersionAsync(Guid streamId, CancellationToken cancellationToken)
    {
        var last = await _events
            .Find(e => e.StreamId == streamId)
            .SortByDescending(e => e.Version)
            .Project(e => (int?)e.Version)
            .FirstOrDefaultAsync(cancellationToken);

        return last ?? 0;
    }

    private static EventDocument ToDocument(
        Guid streamId, Guid customerId, int version, IDomainEvent @event, EventMetadata metadata) => new()
    {
        EventId = Guid.CreateVersion7(),
        StreamId = streamId,
        Version = version,
        EventType = EventTypeRegistry.NameOf(@event),
        CustomerId = customerId,
        Data = @event.ToBsonDocument(@event.GetType()),
        Metadata = new EventMetadataDocument
        {
            OccurredAt = metadata.OccurredAt.UtcDateTime,
            PerformedBy = metadata.PerformedBy,
            CorrelationId = metadata.CorrelationId,
        },
    };

    private static StoredEvent ToStoredEvent(EventDocument document)
    {
        var data = (IDomainEvent)BsonSerializer.Deserialize(document.Data, EventTypeRegistry.TypeOf(document.EventType));

        return new StoredEvent(
            document.EventId,
            document.StreamId,
            document.CustomerId,
            document.Version,
            document.EventType,
            data,
            new EventMetadata(
                new DateTimeOffset(DateTime.SpecifyKind(document.Metadata.OccurredAt, DateTimeKind.Utc)),
                document.Metadata.PerformedBy,
                document.Metadata.CorrelationId));
    }

    private static ConcurrencyException StreamChanged(Guid streamId, int expectedVersion, int? actualVersion) =>
        new($"O pagamento {streamId} foi alterado por outra operação " +
            $"(versão esperada {expectedVersion}{(actualVersion is null ? "" : $", atual {actualVersion}")}). " +
            "Recarregue os dados e tente novamente.");
}
