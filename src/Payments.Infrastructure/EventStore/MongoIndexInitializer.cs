using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Payments.Infrastructure.EventStore;

/// <summary>Cria os índices do event store na inicialização (operação idempotente).</summary>
internal sealed class MongoIndexInitializer(IMongoDatabase database, IOptions<MongoDbOptions> options) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var events = database.GetCollection<EventDocument>(options.Value.EventsCollection);
        var keys = Builders<EventDocument>.IndexKeys;

        await events.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<EventDocument>(
                keys.Ascending(e => e.StreamId).Ascending(e => e.Version),
                new CreateIndexOptions { Name = "ux_stream_version", Unique = true }),
            new CreateIndexModel<EventDocument>(
                keys.Ascending(e => e.CustomerId).Ascending(e => e.StreamId).Ascending(e => e.Version),
                new CreateIndexOptions { Name = "ix_customer_stream_version" }),
        ], cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
