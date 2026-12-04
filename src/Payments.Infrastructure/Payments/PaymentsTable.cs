using System.Globalization;
using System.Text.Json;
using Dapper;
using MySqlConnector;
using Payments.Domain.Payments;

namespace Payments.Infrastructure.Payments;

/// <summary>Linha da tabela payments com as colunas que o domínio conhece.</summary>
internal sealed class PaymentRow
{
    public Guid PaymentId { get; init; }
    public Guid CustomerId { get; init; }
    public decimal Amount { get; init; }
    public string Currency { get; init; } = null!;
    public DateOnly PaymentDate { get; init; }
    public string Method { get; init; } = null!;
    public string? Description { get; init; }

    /// <summary>Converte para o value object do domínio, sem validar (é um fato já gravado no banco).</summary>
    public PaymentDetails ToDetails() =>
        Enum.TryParse<PaymentMethod>(Method, ignoreCase: true, out var method)
            ? PaymentDetails.FromHistory(Amount, Currency, PaymentDate, method, Description)
            : throw new InvalidOperationException(
                $"Pagamento {PaymentId}: método '{Method}' na tabela payments não é conhecido pelo domínio.");
}

/// <summary>
/// Acesso à tabela legada payments. A estrutura dela NÃO é alterada: aqui só há INSERT, UPDATE das
/// colunas que o domínio conhece e DELETE físico — exatamente o que os processos legados já esperam.
/// </summary>
internal static class PaymentsTable
{
    /// <summary>
    /// "Impressão digital" das colunas que o domínio conhece. Calculada sempre pelo MySQL, para ser
    /// idêntica na gravação pela API e na reconciliação (que compara milhares de linhas num único SELECT).
    /// </summary>
    public static string RowHashSql(string alias) =>
        $"MD5(CONCAT_WS('|', CAST({alias}.amount AS CHAR), {alias}.currency, " +
        $"DATE_FORMAT({alias}.payment_date, '%Y-%m-%d'), {alias}.method, IFNULL({alias}.description, '<null>')))";

    private const string SelectRow = """
        SELECT payment_id AS PaymentId, customer_id AS CustomerId, amount AS Amount, currency AS Currency,
               payment_date AS PaymentDate, method AS Method, description AS Description
          FROM payments
        """;

    public static Task<PaymentRow?> GetForUpdateAsync(
        MySqlConnection connection, MySqlTransaction transaction, Guid paymentId, CancellationToken cancellationToken) =>
        connection.QuerySingleOrDefaultAsync<PaymentRow>(new CommandDefinition(
            $"{SelectRow} WHERE payment_id = @paymentId FOR UPDATE",
            new { paymentId }, transaction, cancellationToken: cancellationToken));

    public static Task<string?> GetRowHashAsync(
        MySqlConnection connection, MySqlTransaction transaction, Guid paymentId, CancellationToken cancellationToken) =>
        connection.QuerySingleOrDefaultAsync<string?>(new CommandDefinition(
            $"SELECT {RowHashSql("p")} FROM payments p WHERE p.payment_id = @paymentId",
            new { paymentId }, transaction, cancellationToken: cancellationToken));

    public static Task InsertAsync(
        MySqlConnection connection, MySqlTransaction transaction, Guid paymentId, Guid customerId,
        PaymentDetails details, CancellationToken cancellationToken) =>
        connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO payments (payment_id, customer_id, amount, currency, payment_date, method, description)
            VALUES (@paymentId, @customerId, @Amount, @Currency, @PaymentDate, @Method, @Description)
            """,
            new { paymentId, customerId, details.Amount, details.Currency, details.PaymentDate, Method = details.Method.ToString(), details.Description },
            transaction, cancellationToken: cancellationToken));

    /// <summary>Atualiza só as colunas do domínio: colunas que só o legado usa ficam como estão.</summary>
    public static Task UpdateAsync(
        MySqlConnection connection, MySqlTransaction transaction, Guid paymentId,
        PaymentDetails details, CancellationToken cancellationToken) =>
        connection.ExecuteAsync(new CommandDefinition("""
            UPDATE payments
               SET amount = @Amount, currency = @Currency, payment_date = @PaymentDate,
                   method = @Method, description = @Description
             WHERE payment_id = @paymentId
            """,
            new { paymentId, details.Amount, details.Currency, details.PaymentDate, Method = details.Method.ToString(), details.Description },
            transaction, cancellationToken: cancellationToken));

    public static Task DeleteAsync(
        MySqlConnection connection, MySqlTransaction transaction, Guid paymentId, CancellationToken cancellationToken) =>
        connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM payments WHERE payment_id = @paymentId",
            new { paymentId }, transaction, cancellationToken: cancellationToken));

    // -----------------------------------------------------------------------------------------
    // Imagem completa da linha (TODAS as colunas, inclusive as que só o legado usa).
    // Guardada junto de cada evento: é o que permite restaurar um excluído com a linha idêntica.
    // -----------------------------------------------------------------------------------------

    /// <summary>Lê a linha inteira como JSON { coluna: valor-em-texto }. Null se não existe.</summary>
    public static async Task<string?> ReadRowImageAsync(
        MySqlConnection connection, MySqlTransaction transaction, Guid paymentId, CancellationToken cancellationToken)
    {
        await using var command = new MySqlCommand("SELECT * FROM payments WHERE payment_id = @paymentId", connection, transaction);
        command.Parameters.AddWithValue("@paymentId", paymentId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            return null;

        var image = new Dictionary<string, string?>();
        for (var i = 0; i < reader.FieldCount; i++)
            image[reader.GetName(i)] = reader.IsDBNull(i) ? null : ToInvariantText(reader.GetValue(i));

        return JsonSerializer.Serialize(image);
    }

    /// <summary>
    /// Recria a linha apagada a partir da última imagem completa, sobrepondo os dados do domínio.
    /// Sem imagem (ex.: eventos antigos), insere só as colunas do domínio.
    /// </summary>
    public static async Task RecreateAsync(
        MySqlConnection connection, MySqlTransaction transaction, Guid paymentId, Guid customerId,
        PaymentDetails details, string? lastRowImage, CancellationToken cancellationToken)
    {
        if (lastRowImage is null)
        {
            await InsertAsync(connection, transaction, paymentId, customerId, details, cancellationToken);
            return;
        }

        var row = JsonSerializer.Deserialize<Dictionary<string, string?>>(lastRowImage)!;
        row["payment_id"] = paymentId.ToString();
        row["customer_id"] = customerId.ToString();
        row["amount"] = details.Amount.ToString(CultureInfo.InvariantCulture);
        row["currency"] = details.Currency;
        row["payment_date"] = details.PaymentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        row["method"] = details.Method.ToString();
        row["description"] = details.Description;

        // Só colunas que existem hoje na tabela (a estrutura pode ter mudado desde a imagem).
        var existingColumns = (await connection.QueryAsync<string>(new CommandDefinition("""
            SELECT COLUMN_NAME FROM information_schema.COLUMNS
             WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'payments'
            """, transaction: transaction, cancellationToken: cancellationToken))).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var columns = row.Keys.Where(existingColumns.Contains).ToList();
        var sql = $"INSERT INTO payments ({string.Join(", ", columns.Select(c => $"`{c}`"))}) " +
                  $"VALUES ({string.Join(", ", columns.Select((_, i) => $"@p{i}"))})";

        await using var command = new MySqlCommand(sql, connection, transaction);
        for (var i = 0; i < columns.Count; i++)
            command.Parameters.AddWithValue($"@p{i}", (object?)row[columns[i]] ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string ToInvariantText(object value) => value switch
    {
        DateTime d when d.TimeOfDay == TimeSpan.Zero => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        byte[] b => Convert.ToBase64String(b),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString()!
    };
}
