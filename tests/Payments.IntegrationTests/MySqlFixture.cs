using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Payments.Application;
using Payments.Application.Abstractions;
using Payments.Infrastructure;
using Payments.Infrastructure.MySql;
using Testcontainers.MySql;

namespace Payments.IntegrationTests;

/// <summary>
/// Um MySQL 8.4 real (Testcontainers), com a tabela legada payments criada pelo MESMO script do docker-compose
/// e as tabelas do event store criadas pela aplicação. Exige Docker rodando.
/// </summary>
public sealed class MySqlFixture : IAsyncLifetime
{
    private readonly MySqlContainer _container = new MySqlBuilder()
        .WithImage("mysql:8.4")
        .WithDatabase("payments")
        .WithUsername("payments")
        .WithPassword("payments")
        .Build();

    public ServiceProvider Services { get; private set; } = null!;
    public string ConnectionString { get; private set; } = null!;
    public TestRequestContext User { get; } = new();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString() + ";GuidFormat=Char36";

        await using (var connection = new MySqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await connection.ExecuteAsync(await File.ReadAllTextAsync(LegacyInitScript()));
            await EventStoreSchema.EnsureCreatedAsync(connection, CancellationToken.None);
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["MySql:ConnectionString"] = ConnectionString })
            .Build();

        Services = new ServiceCollection()
            .AddLogging()
            .AddApplication()
            .AddInfrastructure(configuration)
            .AddSingleton<IRequestContext>(User)
            .BuildServiceProvider();

        // Carga inicial antes dos testes: a partir daqui, linha nova sem histórico = incluída pelo legado.
        await Services.GetRequiredService<IBaselineImporter>().ImportAsync(CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        await Services.DisposeAsync();
        await _container.DisposeAsync();
    }

    public T Get<T>() where T : notnull => Services.CreateScope().ServiceProvider.GetRequiredService<T>();

    /// <summary>Executa SQL direto na tabela, como faria um processo legado.</summary>
    public async Task<int> LegacySqlAsync(string sql, object? args = null)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        return await connection.ExecuteAsync(sql, args);
    }

    public async Task<T?> ScalarAsync<T>(string sql, object? args = null)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        return await connection.ExecuteScalarAsync<T>(sql, args);
    }

    private static string LegacyInitScript()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Payments.slnx")))
            dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("Raiz do repositório não encontrada."),
            "docker", "mysql", "init", "01-legacy-payments.sql");
    }
}

public sealed class TestRequestContext : IRequestContext
{
    public string UserId { get; set; } = "maria";
    public string CorrelationId => "integration-test";
}

[CollectionDefinition(nameof(MySqlCollection))]
public sealed class MySqlCollection : ICollectionFixture<MySqlFixture>;
