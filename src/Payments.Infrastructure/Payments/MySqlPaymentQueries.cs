using Dapper;
using Payments.Application.Abstractions;
using Payments.Application.Payments;
using Payments.Infrastructure.MySql;

namespace Payments.Infrastructure.Payments;

/// <summary>
/// Estado atual lido direto da tabela payments, que é atualizada na mesma transação do evento:
/// o cliente sempre vê o dado atual, e o excluído some na hora (a linha não existe mais).
/// A versão vem de payment_streams (a tabela payments não tem coluna de versão).
/// </summary>
internal sealed class MySqlPaymentQueries(MySqlConnectionFactory connections) : IPaymentQueries
{
    private const string Select = """
        SELECT p.payment_id AS PaymentId, p.customer_id AS CustomerId, p.amount AS Amount, p.currency AS Currency,
               p.payment_date AS PaymentDate, p.method AS Method, p.description AS Description,
               COALESCE(s.version, 0) AS Version
          FROM payments p
          LEFT JOIN payment_streams s ON s.stream_id = p.payment_id
        """;

    public async Task<PaymentResponse?> GetCurrentAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<CurrentRow>(new CommandDefinition(
            $"{Select} WHERE p.payment_id = @paymentId", new { paymentId }, cancellationToken: cancellationToken));
        return row?.ToResponse();
    }

    public async Task<IReadOnlyList<PaymentResponse>> ListByCustomerAsync(Guid customerId, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<CurrentRow>(new CommandDefinition(
            $"{Select} WHERE p.customer_id = @customerId ORDER BY p.payment_date DESC, p.payment_id",
            new { customerId }, cancellationToken: cancellationToken));
        return rows.Select(r => r.ToResponse()).ToList();
    }

    public async Task<IReadOnlyList<Guid>> ListDeletedIdsAsync(Guid customerId, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        var ids = await connection.QueryAsync<Guid>(new CommandDefinition(
            "SELECT stream_id FROM payment_streams WHERE customer_id = @customerId AND status = 'deleted'",
            new { customerId }, cancellationToken: cancellationToken));
        return ids.ToList();
    }

    private sealed class CurrentRow
    {
        public Guid PaymentId { get; init; }
        public Guid CustomerId { get; init; }
        public decimal Amount { get; init; }
        public string Currency { get; init; } = null!;
        public DateOnly PaymentDate { get; init; }
        public string Method { get; init; } = null!;
        public string? Description { get; init; }
        public int Version { get; init; }

        public PaymentResponse ToResponse()
        {
            var details = new PaymentRow
            {
                PaymentId = PaymentId, CustomerId = CustomerId, Amount = Amount, Currency = Currency,
                PaymentDate = PaymentDate, Method = Method, Description = Description,
            }.ToDetails();
            return new PaymentResponse(PaymentId, CustomerId, Version, details.Amount, details.Currency,
                details.PaymentDate, details.Method, details.Description, IsDeleted: false);
        }
    }
}
