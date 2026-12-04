using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MySqlConnector;

namespace Payments.Infrastructure.MySql;

/// <summary>
/// Tabelas NOVAS do event store. A tabela legada "payments" não é criada nem alterada aqui:
/// na aplicação real ela já existe (na POC é criada por docker/mysql/init/01-legacy-payments.sql).
/// </summary>
public static class EventStoreSchema
{
    public const string Sql = """
        -- Catálogo de streams: versão atual, situação e "impressão digital" da linha em payments.
        -- Faz o controle de concorrência sem precisar de coluna de versão na tabela payments.
        CREATE TABLE IF NOT EXISTS payment_streams (
          stream_id   CHAR(36)                 NOT NULL PRIMARY KEY,   -- = payments.payment_id
          customer_id CHAR(36)                 NOT NULL,
          version     INT                      NOT NULL,
          status      ENUM('active','deleted') NOT NULL,
          row_hash    CHAR(32)                 NULL,                   -- hash dos dados que a API gravou por último
          created_at  DATETIME(6)              NOT NULL,
          updated_at  DATETIME(6)              NOT NULL,
          INDEX ix_streams_customer_status (customer_id, status, updated_at)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

        -- Event store: append-only. Em produção, o usuário da aplicação só tem INSERT/SELECT aqui.
        -- data/row_image em LONGTEXT (com validação de JSON) para preservar o texto exato do evento:
        -- o tipo JSON do MySQL normaliza números (ex.: decimais viram double).
        CREATE TABLE IF NOT EXISTS payment_events (
          id             BIGINT UNSIGNED AUTO_INCREMENT PRIMARY KEY,           -- posição global (assinantes futuros)
          event_id       CHAR(36)     NOT NULL,
          stream_id      CHAR(36)     NOT NULL,
          version        INT          NOT NULL,
          customer_id    CHAR(36)     NOT NULL,
          event_type     VARCHAR(100) NOT NULL,                                -- nome estável (EventTypeRegistry)
          schema_version SMALLINT     NOT NULL DEFAULT 1,                      -- para upcasting no futuro
          data           LONGTEXT     NOT NULL CHECK (JSON_VALID(data)),
          row_image      LONGTEXT     NULL     CHECK (row_image IS NULL OR JSON_VALID(row_image)),
          occurred_at    DATETIME(6)  NOT NULL,
          performed_by   VARCHAR(100) NOT NULL,
          correlation_id VARCHAR(100) NOT NULL,
          source         ENUM('api','import','legacy') NOT NULL,
          UNIQUE KEY ux_event_id (event_id),
          UNIQUE KEY ux_stream_version (stream_id, version),
          INDEX ix_customer_stream (customer_id, stream_id, version),
          INDEX ix_customer_occurred (customer_id, occurred_at)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

        -- Marcadores do event store (ex.: carga inicial concluída).
        CREATE TABLE IF NOT EXISTS event_store_settings (
          name       VARCHAR(100) NOT NULL PRIMARY KEY,
          value      VARCHAR(200) NOT NULL,
          updated_at DATETIME(6)  NOT NULL
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
        """;

    public static async Task EnsureCreatedAsync(MySqlConnection connection, CancellationToken cancellationToken) =>
        await connection.ExecuteAsync(new CommandDefinition(Sql, cancellationToken: cancellationToken));
}

/// <summary>Cria as tabelas do event store na inicialização, esperando o MySQL ficar disponível.</summary>
internal sealed class EventStoreSchemaInitializer(
    MySqlConnectionFactory connections,
    ILogger<EventStoreSchemaInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var connection = await connections.OpenAsync(cancellationToken);
                await EventStoreSchema.EnsureCreatedAsync(connection, cancellationToken);
                return;
            }
            catch (MySqlException ex) when (attempt < 30)
            {
                logger.LogWarning("MySQL indisponível ({Message}). Nova tentativa em 2s ({Attempt}/30)...", ex.Message, attempt);
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
