using Dapper;
using MySqlConnector;
using Payments.Infrastructure.EventStore;

namespace Payments.Infrastructure.Payments;

internal sealed class StreamRow
{
    public Guid StreamId { get; init; }
    public Guid CustomerId { get; init; }
    public int Version { get; init; }
    public string Status { get; init; } = null!;
    public string? RowHash { get; init; }

    public bool IsDeleted => Status == "deleted";
}

internal static class StreamsTable
{
    /// <summary>Trava o stream (ordem fixa de travas: payment_streams → payments, evita deadlock).</summary>
    public static Task<StreamRow?> GetForUpdateAsync(
        MySqlConnection connection, MySqlTransaction transaction, Guid streamId, CancellationToken cancellationToken) =>
        connection.QuerySingleOrDefaultAsync<StreamRow>(new CommandDefinition("""
            SELECT stream_id AS StreamId, customer_id AS CustomerId, version AS Version, status AS Status, row_hash AS RowHash
              FROM payment_streams WHERE stream_id = @streamId FOR UPDATE
            """, new { streamId }, transaction, cancellationToken: cancellationToken));
}
