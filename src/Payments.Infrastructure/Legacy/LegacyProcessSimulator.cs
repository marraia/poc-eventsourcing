using Dapper;
using Payments.Infrastructure.MySql;

namespace Payments.Infrastructure.Legacy;

/// <summary>
/// SOMENTE PARA DEMONSTRAÇÃO: faz o que um processo legado faria — SQL direto na tabela payments,
/// sem passar pela API e sem gravar evento. Serve para ver a reconciliação registrar o fato no histórico.
/// Só é exposto pela API em ambiente de desenvolvimento.
/// </summary>
public sealed class LegacyProcessSimulator(MySqlConnectionFactory connections)
{
    public async Task<bool> UpdateAmountAsync(Guid paymentId, decimal amount, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE payments SET amount = @amount WHERE payment_id = @paymentId",
            new { paymentId, amount }, cancellationToken: cancellationToken)) > 0;
    }

    public async Task<bool> DeleteAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM payments WHERE payment_id = @paymentId",
            new { paymentId }, cancellationToken: cancellationToken)) > 0;
    }

    public async Task<Guid> InsertAsync(Guid customerId, decimal amount, string description, CancellationToken cancellationToken)
    {
        var paymentId = Guid.NewGuid();
        await using var connection = await connections.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO payments (payment_id, customer_id, amount, currency, payment_date, method, description, cost_center)
            VALUES (@paymentId, @customerId, @amount, 'BRL', CURRENT_DATE, 'BankSlip', @description, 'CC-LEGADO')
            """, new { paymentId, customerId, amount, description }, cancellationToken: cancellationToken));
        return paymentId;
    }
}
