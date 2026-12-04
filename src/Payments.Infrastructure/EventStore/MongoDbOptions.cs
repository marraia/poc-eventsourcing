namespace Payments.Infrastructure.EventStore;

public sealed class MongoDbOptions
{
    public const string SectionName = "MongoDb";

    public string ConnectionString { get; set; } = "mongodb://localhost:17018";
    public string Database { get; set; } = "payments";
    public string EventsCollection { get; set; } = "events";
}
