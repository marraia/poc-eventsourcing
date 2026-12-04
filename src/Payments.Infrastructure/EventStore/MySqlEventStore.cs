using Dapper;
using MySqlConnector;
using Payments.Application.Abstractions;
using Payments.Domain.Abstractions;
using Payments.Infrastructure.MySql;

namespace Payments.Infrastructure.EventStore;

public enum StreamStatus { Active, Deleted }

/// <summary>Estado do stream depois do append: situação e hash da linha em payments.</summary>
internal sealed record StreamState(StreamStatus Status, string? RowHash);

/// <summary>
/// Event store sobre MySQL (tabelas payment_events + payment_streams, na MESMA base de payments).
/// Estar no mesmo banco é o que permite gravar o evento e a tabela payments na mesma transação.
/// </summary>
internal sealed class MySqlEventStore(MySqlConnectionFactory connections) : IEventStore
{
    private const string SelectEvents = """
        SELECT event_id AS EventId, stream_id AS StreamId, customer_id AS CustomerId, version AS Version,
               event_type AS EventType, data AS Data, occurred_at AS OccurredAt, performed_by AS PerformedBy,
               correlation_id AS CorrelationId, source AS Source
          FROM payment_events
        """;

    public async Task<IReadOnlyList<StoredEvent>> ReadStreamAsync(Guid streamId, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return await ReadStreamAsync(connection, null, streamId, cancellationToken);
    }

    public async Task<IReadOnlyList<StoredEvent>> ReadByCustomerAsync(Guid customerId, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<EventRow>(new CommandDefinition(
            $"{SelectEvents} WHERE customer_id = @customerId ORDER BY stream_id, version",
            new { customerId }, cancellationToken: cancellationToken));
        return rows.Select(ToStoredEvent).ToList();
    }

    /// <summary>Leitura dentro de uma transação já aberta (usada para decidir sobre o estado mais recente).</summary>
    internal static async Task<IReadOnlyList<StoredEvent>> ReadStreamAsync(
        MySqlConnection connection, MySqlTransaction? transaction, Guid streamId, CancellationToken cancellationToken)
    {
        var rows = await connection.QueryAsync<EventRow>(new CommandDefinition(
            $"{SelectEvents} WHERE stream_id = @streamId ORDER BY version",
            new { streamId }, transaction, cancellationToken: cancellationToken));
        return rows.Select(ToStoredEvent).ToList();
    }

    /// <summary>
    /// Anexa eventos ao stream DENTRO da transação do chamador. Concorrência otimista:
    /// a versão do stream em payment_streams precisa ser exatamente <paramref name="expectedVersion"/>.
    /// </summary>
    internal static async Task AppendAsync(
        MySqlConnection connection,
        MySqlTransaction transaction,
        Guid streamId,
        Guid customerId,
        int expectedVersion,
        IReadOnlyList<IDomainEvent> events,
        EventMetadata metadata,
        string? rowImage,
        StreamState state,
        CancellationToken cancellationToken)
    {
        if (events.Count == 0)
            return;

        var newVersion = expectedVersion + events.Count;
        var status = state.Status == StreamStatus.Active ? "active" : "deleted";
        var now = metadata.OccurredAt.UtcDateTime;

        try
        {
            if (expectedVersion == 0)
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO payment_streams (stream_id, customer_id, version, status, row_hash, created_at, updated_at)
                    VALUES (@streamId, @customerId, @newVersion, @status, @rowHash, @now, @now)
                    """, new { streamId, customerId, newVersion, status, rowHash = state.RowHash, now },
                    transaction, cancellationToken: cancellationToken));
            }
            else
            {
                var updated = await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE payment_streams
                       SET version = @newVersion, status = @status, row_hash = @rowHash, updated_at = @now
                     WHERE stream_id = @streamId AND version = @expectedVersion
                    """, new { streamId, expectedVersion, newVersion, status, rowHash = state.RowHash, now },
                    transaction, cancellationToken: cancellationToken));

                if (updated == 0)
                    throw StreamChanged(streamId, expectedVersion);
            }

            for (var i = 0; i < events.Count; i++)
            {
                var @event = events[i];
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO payment_events
                      (event_id, stream_id, version, customer_id, event_type, data, row_image,
                       occurred_at, performed_by, correlation_id, source)
                    VALUES
                      (@eventId, @streamId, @version, @customerId, @eventType, @data, @rowImage,
                       @occurredAt, @performedBy, @correlationId, @source)
                    """,
                    new
                    {
                        eventId = Guid.CreateVersion7(),
                        streamId,
                        version = expectedVersion + i + 1,
                        customerId,
                        eventType = EventTypeRegistry.NameOf(@event),
                        data = EventSerializer.Serialize(@event),
                        rowImage,
                        occurredAt = now,
                        performedBy = metadata.PerformedBy,
                        correlationId = metadata.CorrelationId,
                        source = metadata.Source,
                    },
                    transaction, cancellationToken: cancellationToken));
            }
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            // Outra operação criou o mesmo stream ou gravou a mesma versão: segunda barreira de concorrência.
            throw StreamChanged(streamId, expectedVersion);
        }
    }

    /// <summary>Última "foto" completa da linha em payments registrada no stream (inclui colunas do legado).</summary>
    internal static Task<string?> GetLastRowImageAsync(
        MySqlConnection connection, MySqlTransaction transaction, Guid streamId, CancellationToken cancellationToken) =>
        connection.QuerySingleOrDefaultAsync<string?>(new CommandDefinition("""
            SELECT row_image FROM payment_events
             WHERE stream_id = @streamId AND row_image IS NOT NULL
             ORDER BY version DESC LIMIT 1
            """, new { streamId }, transaction, cancellationToken: cancellationToken));

    private static StoredEvent ToStoredEvent(EventRow row) => new(
        row.EventId,
        row.StreamId,
        row.CustomerId,
        row.Version,
        row.EventType,
        EventSerializer.Deserialize(row.EventType, row.Data),
        new EventMetadata(
            new DateTimeOffset(DateTime.SpecifyKind(row.OccurredAt, DateTimeKind.Utc)),
            row.PerformedBy,
            row.CorrelationId,
            row.Source));

    private static ConcurrencyException StreamChanged(Guid streamId, int expectedVersion) =>
        new($"O pagamento {streamId} foi alterado por outra operação (versão esperada {expectedVersion}). " +
            "Recarregue os dados e tente novamente.");

    private sealed class EventRow
    {
        public Guid EventId { get; init; }
        public Guid StreamId { get; init; }
        public Guid CustomerId { get; init; }
        public int Version { get; init; }
        public string EventType { get; init; } = null!;
        public string Data { get; init; } = null!;
        public DateTime OccurredAt { get; init; }
        public string PerformedBy { get; init; } = null!;
        public string CorrelationId { get; init; } = null!;
        public string Source { get; init; } = null!;
    }
}
