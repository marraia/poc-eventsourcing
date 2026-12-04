using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Payments.Application.Abstractions;
using Payments.Infrastructure.EventStore;
using Payments.Infrastructure.Persistence;

namespace Payments.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        MongoSerialization.Configure();

        services.Configure<MongoDbOptions>(configuration.GetSection(MongoDbOptions.SectionName));

        services.AddSingleton<IMongoClient>(sp =>
            new MongoClient(sp.GetRequiredService<IOptions<MongoDbOptions>>().Value.ConnectionString));
        services.AddSingleton(sp =>
            sp.GetRequiredService<IMongoClient>()
                .GetDatabase(sp.GetRequiredService<IOptions<MongoDbOptions>>().Value.Database));

        services.AddSingleton<IEventStore, MongoEventStore>();
        services.AddScoped<IPaymentRepository, EventSourcedPaymentRepository>();
        services.AddSingleton(TimeProvider.System);
        services.AddHostedService<MongoIndexInitializer>();

        return services;
    }
}
