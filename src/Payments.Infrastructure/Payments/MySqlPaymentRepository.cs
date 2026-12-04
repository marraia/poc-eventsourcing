using Payments.Application.Abstractions;
using Payments.Domain.Payments;
using Payments.Infrastructure.EventStore;
using Payments.Infrastructure.Legacy;
using Payments.Infrastructure.MySql;

namespace Payments.Infrastructure.Payments;

/// <summary>
/// Grava, NA MESMA TRANSAÇÃO do MySQL:
///   1. o(s) evento(s) em payment_events (fonte da verdade do histórico);
///   2. a mudança na tabela payments (INSERT, UPDATE ou DELETE físico) — o estado atual que os
///      processos existentes já leem, sempre atualizado;
///   3. a versão e a impressão digital da linha em payment_streams.
/// Ou tudo é gravado, ou nada: o histórico nunca diverge da tabela por causa da API.
/// </summary>
internal sealed class MySqlPaymentRepository(
    MySqlConnectionFactory connections,
    LegacySynchronizer legacy,
    IRequestContext requestContext,
    TimeProvider timeProvider) : IPaymentRepository
{
    public async Task<Payment> GetAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // Se um processo legado mexeu na linha e a reconciliação ainda não registrou, registra agora:
        // a decisão do comando é tomada sobre o estado REAL, e quem estava vendo a versão antiga recebe 409.
        var payment = await legacy.SynchronizeAsync(connection, transaction, paymentId, cancellationToken)
            ?? throw new NotFoundException($"Pagamento {paymentId} não encontrado.");

        await transaction.CommitAsync(cancellationToken);
        return payment;
    }

    public async Task SaveAsync(Payment payment, CancellationToken cancellationToken)
    {
        if (payment.UncommittedEvents.Count == 0)
            return;

        await using var connection = await connections.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        var expectedVersion = payment.PersistedVersion;
        var stream = await StreamsTable.GetForUpdateAsync(connection, transaction, payment.Id, cancellationToken);

        if (stream is not null)
        {
            // Alguém (API ou legado) mexeu depois que carregamos o agregado.
            if (stream.Version != expectedVersion)
                throw new ConcurrencyException(
                    $"O pagamento {payment.Id} foi alterado por outra operação. Recarregue os dados e tente novamente.");

            var currentHash = await PaymentsTable.GetRowHashAsync(connection, transaction, payment.Id, cancellationToken);
            if (currentHash != stream.RowHash)
                throw new ConcurrencyException(
                    $"O pagamento {payment.Id} foi alterado fora do sistema (direto na tabela payments). " +
                    "Recarregue os dados: a alteração será registrada no histórico.");
        }

        var wasDeleted = stream?.IsDeleted ?? false;
        string? rowImage;

        if (stream is null)
        {
            await PaymentsTable.InsertAsync(connection, transaction, payment.Id, payment.CustomerId, payment.Details, cancellationToken);
            rowImage = await PaymentsTable.ReadRowImageAsync(connection, transaction, payment.Id, cancellationToken);
        }
        else if (payment.IsDeleted && !wasDeleted)
        {
            // Excluir: guarda a linha completa no evento ANTES do DELETE físico. É dela que o Restore recria.
            rowImage = await PaymentsTable.ReadRowImageAsync(connection, transaction, payment.Id, cancellationToken);
            await PaymentsTable.DeleteAsync(connection, transaction, payment.Id, cancellationToken);
        }
        else if (!payment.IsDeleted && wasDeleted)
        {
            // Restaurar: a linha não existe mais em payments; é recriada a partir do event store.
            var lastImage = await MySqlEventStore.GetLastRowImageAsync(connection, transaction, payment.Id, cancellationToken);
            await PaymentsTable.RecreateAsync(connection, transaction, payment.Id, payment.CustomerId, payment.Details, lastImage, cancellationToken);
            rowImage = await PaymentsTable.ReadRowImageAsync(connection, transaction, payment.Id, cancellationToken);
        }
        else
        {
            await PaymentsTable.UpdateAsync(connection, transaction, payment.Id, payment.Details, cancellationToken);
            rowImage = await PaymentsTable.ReadRowImageAsync(connection, transaction, payment.Id, cancellationToken);
        }

        var rowHash = payment.IsDeleted
            ? null
            : await PaymentsTable.GetRowHashAsync(connection, transaction, payment.Id, cancellationToken);

        await MySqlEventStore.AppendAsync(
            connection, transaction, payment.Id, payment.CustomerId, expectedVersion, payment.UncommittedEvents,
            new EventMetadata(timeProvider.GetUtcNow(), requestContext.UserId, requestContext.CorrelationId, EventSources.Api),
            rowImage,
            new StreamState(payment.IsDeleted ? StreamStatus.Deleted : StreamStatus.Active, rowHash),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        payment.MarkEventsAsCommitted();
    }
}
