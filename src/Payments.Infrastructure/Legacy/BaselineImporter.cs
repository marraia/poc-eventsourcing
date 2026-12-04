using Dapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MySqlConnector;
using Payments.Application.Abstractions;
using Payments.Domain.Payments;
using Payments.Infrastructure.EventStore;
using Payments.Infrastructure.MySql;
using Payments.Infrastructure.Payments;

namespace Payments.Infrastructure.Legacy;

/// <summary>
/// Carga inicial: cada linha de payments que ainda não tem histórico vira um stream com o evento
/// PaymentImported ("já existia antes do event store"). Idempotente: pode ser executada de novo.
/// </summary>
internal sealed class BaselineImporter(
    MySqlConnectionFactory connections,
    IOptions<LegacyCaptureOptions> options,
    TimeProvider timeProvider,
    ILogger<BaselineImporter> logger) : IBaselineImporter
{
    private const string CompletedSetting = "baseline_import_completed_at";

    public async Task<BaselineImportResult> ImportAsync(CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var alreadyCompleted = await IsCompletedAsync(connection, cancellationToken);

        var imported = 0;
        while (true)
        {
            var pending = (await connection.QueryAsync<Guid>(new CommandDefinition($"""
                SELECT p.payment_id FROM payments p
                  LEFT JOIN payment_streams s ON s.stream_id = p.payment_id
                 WHERE s.stream_id IS NULL
                 LIMIT {options.Value.BatchSize}
                """, cancellationToken: cancellationToken))).ToList();

            if (pending.Count == 0)
                break;

            foreach (var paymentId in pending)
                imported += await ImportOneAsync(connection, paymentId, cancellationToken);
        }

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO event_store_settings (name, value, updated_at) VALUES (@name, @value, @now)
            ON DUPLICATE KEY UPDATE updated_at = updated_at
            """, new { name = CompletedSetting, value = timeProvider.GetUtcNow().ToString("O"), now = timeProvider.GetUtcNow().UtcDateTime },
            cancellationToken: cancellationToken));

        if (imported > 0)
            logger.LogInformation("Carga inicial: {Count} pagamento(s) importado(s) para o event store.", imported);

        return new BaselineImportResult(imported, alreadyCompleted);
    }

    internal static async Task<bool> IsCompletedAsync(MySqlConnection connection, CancellationToken cancellationToken) =>
        await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM event_store_settings WHERE name = @name",
            new { name = CompletedSetting }, cancellationToken: cancellationToken)) > 0;

    private async Task<int> ImportOneAsync(MySqlConnection connection, Guid paymentId, CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            if (await StreamsTable.GetForUpdateAsync(connection, transaction, paymentId, cancellationToken) is not null)
                return 0; // alguém criou o stream nesse meio-tempo

            var row = await PaymentsTable.GetForUpdateAsync(connection, transaction, paymentId, cancellationToken);
            if (row is null)
                return 0;

            var payment = Payment.Import(row.PaymentId, row.CustomerId, row.ToDetails());

            await MySqlEventStore.AppendAsync(
                connection, transaction, payment.Id, payment.CustomerId, expectedVersion: 0, payment.UncommittedEvents,
                new EventMetadata(timeProvider.GetUtcNow(), SystemActors.BaselineImport, "baseline-import", EventSources.Import),
                await PaymentsTable.ReadRowImageAsync(connection, transaction, paymentId, cancellationToken),
                new StreamState(StreamStatus.Active, await PaymentsTable.GetRowHashAsync(connection, transaction, paymentId, cancellationToken)),
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return 1;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogWarning(ex, "Carga inicial: pagamento {PaymentId} não importado.", paymentId);
            return 0;
        }
    }
}
