using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.Serializers;

namespace Payments.Infrastructure.EventStore;

internal static class MongoSerialization
{
    private static int _configured;

    public static void Configure()
    {
        if (Interlocked.Exchange(ref _configured, 1) == 1)
            return;

        BsonSerializer.RegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
        BsonSerializer.RegisterSerializer(new DecimalSerializer(BsonType.Decimal128)); // sem perda de precisão
        BsonSerializer.RegisterSerializer(new NullableSerializer<decimal>(new DecimalSerializer(BsonType.Decimal128)));
        BsonSerializer.RegisterSerializer(new DateOnlySerializer(BsonType.String));

        ConventionRegistry.Register(
            "payments-conventions",
            new ConventionPack
            {
                new CamelCaseElementNameConvention(),
                new EnumRepresentationConvention(BsonType.String),
                new IgnoreExtraElementsConvention(true),
            },
            _ => true);

        foreach (var eventType in EventTypeRegistry.AllTypes.Where(t => !BsonClassMap.IsClassMapRegistered(t)))
        {
            var classMap = new BsonClassMap(eventType);
            classMap.AutoMap(); // records posicionais: mapeia pelo construtor
            BsonClassMap.RegisterClassMap(classMap);
        }
    }
}
