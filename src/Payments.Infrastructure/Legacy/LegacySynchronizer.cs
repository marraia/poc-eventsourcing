using Dapper;
using MySqlConnector;
using Payments.Application.Abstractions;
using Payments.Domain.Payments;
using Payments.Infrastructure.EventStore;
using Payments.Infrastructure.Payments;

namespace Payments.Infrastructure.Legacy;

/// <summary>
/// Compara a linha REAL em payments com o que o event store sabe e, se divergirem, registra o fato
/// como evento "fora do sistema". Usado em dois lugares:
///   - na reconciliação periódica (para tudo que o legado mudou);
///   - antes de cada comando da API (verificação no comando: nunca decidir sobre um estado desatualizado).
/// </summary>
internal sealed class LegacySynchronizer(TimeProvider timeProvider)
{
    /// <summary>
    /// Retorna o agregado já sincronizado com a tabela, ou null se o pagamento não existe em lugar nenhum.
    /// Deve rodar dentro da transação do chamador (trava stream e linha).
    /// </summary>
    public async Task<Payment?> SynchronizeAsync(
        MySqlConnection connection, MySqlTransaction transaction, Guid paymentId, CancellationToken cancellationToken)
    {
        var (payment, _) = await SynchronizeWithCountAsync(connection, transaction, paymentId, cancellationToken);
        return payment;
    }

    public async Task<(Payment? Payment, int Recorded)> SynchronizeWithCountAsync(
        MySqlConnection connection, MySqlTransaction transaction, Guid paymentId, CancellationToken cancellationToken)
    {
        // Ordem fixa de travas: payment_streams → payments (a mesma do repositório).
        var stream = await StreamsTable.GetForUpdateAsync(connection, transaction, paymentId, cancellationToken);
        var row = await PaymentsTable.GetForUpdateAsync(connection, transaction, paymentId, cancellationToken);

        if (stream is null && row is null)
            return (null, 0);

        Payment payment;
        if (stream is null)
        {
            // Linha que o legado incluiu e que ainda não tem histórico.
            payment = Payment.RegisterFromOutside(row!.PaymentId, row.CustomerId, row.ToDetails());
        }
        else
        {
            var history = await MySqlEventStore.ReadStreamAsync(connection, transaction, paymentId, cancellationToken);
            payment = Payment.FromHistory(history.Select(e => e.Data));

            if (row is null)
            {
                if (!stream.IsDeleted)
                    payment.RecordDeletionFromOutside();          // o legado apagou a linha
            }
            else
            {
                var currentHash = await PaymentsTable.GetRowHashAsync(connection, transaction, paymentId, cancellationToken);
                if (stream.IsDeleted || currentHash != stream.RowHash)
                {
                    payment.RecordChangeFromOutside(row.ToDetails()); // o legado alterou (ou recriou) a linha

                    if (payment.UncommittedEvents.Count == 0)
                        await RefreshRowHashAsync(connection, transaction, paymentId, currentHash, cancellationToken);
                }
            }
        }

        var recorded = payment.UncommittedEvents.Count;
        if (recorded > 0)
            await AppendLegacyEventsAsync(connection, transaction, payment, rowExists: row is not null, stream?.Version ?? 0, cancellationToken);

        return (payment, recorded);
    }

    private async Task AppendLegacyEventsAsync(
        MySqlConnection connection, MySqlTransaction transaction, Payment payment, bool rowExists,
        int expectedVersion, CancellationToken cancellationToken)
    {
        var rowImage = rowExists
            ? await PaymentsTable.ReadRowImageAsync(connection, transaction, payment.Id, cancellationToken)
            : null; // apagada: a última imagem anterior continua no histórico e é usada para restaurar

        var rowHash = rowExists
            ? await PaymentsTable.GetRowHashAsync(connection, transaction, payment.Id, cancellationToken)
            : null;

        await MySqlEventStore.AppendAsync(
            connection, transaction, payment.Id, payment.CustomerId, expectedVersion, payment.UncommittedEvents,
            new EventMetadata(timeProvider.GetUtcNow(), SystemActors.LegacySystem, $"legacy-{Guid.CreateVersion7()}", EventSources.Legacy),
            rowImage,
            new StreamState(rowExists ? StreamStatus.Active : StreamStatus.Deleted, rowHash),
            cancellationToken);

        payment.MarkEventsAsCommitted();
    }

    /// <summary>A linha mudou só em algo que o domínio não enxerga: atualiza a impressão digital, sem evento.</summary>
    private static Task RefreshRowHashAsync(
        MySqlConnection connection, MySqlTransaction transaction, Guid paymentId, string? rowHash, CancellationToken cancellationToken) =>
        connection.ExecuteAsync(new CommandDefinition(
            "UPDATE payment_streams SET row_hash = @rowHash WHERE stream_id = @paymentId",
            new { paymentId, rowHash }, transaction, cancellationToken: cancellationToken));
}
