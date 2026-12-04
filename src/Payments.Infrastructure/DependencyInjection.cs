using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Payments.Application.Abstractions;
using Payments.Infrastructure.EventStore;
using Payments.Infrastructure.Legacy;
using Payments.Infrastructure.MySql;
using Payments.Infrastructure.Payments;

namespace Payments.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        DapperSetup.Configure();

        services.Configure<MySqlOptions>(configuration.GetSection(MySqlOptions.SectionName));
        services.Configure<LegacyCaptureOptions>(configuration.GetSection(LegacyCaptureOptions.SectionName));

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<MySqlConnectionFactory>();

        // Event store + estado atual (tabela payments), gravados na mesma transação.
        services.AddSingleton<IEventStore, MySqlEventStore>();
        services.AddSingleton<IPaymentQueries, MySqlPaymentQueries>();
        services.AddScoped<IPaymentRepository, MySqlPaymentRepository>();

        // Captura do que o legado grava direto em payments. Ponto de troca: CDC/Datastream.
        services.AddSingleton<LegacySynchronizer>();
        services.AddSingleton<ILegacyChangeCapture, ReconciliationChangeCapture>();
        services.AddSingleton<IBaselineImporter, BaselineImporter>();
        services.AddSingleton<LegacyProcessSimulator>(); // só para demonstração

        // Ordem importa: o schema é criado antes do worker começar.
        services.AddHostedService<EventStoreSchemaInitializer>();
        services.AddHostedService<LegacyCaptureWorker>();

        return services;
    }
}
