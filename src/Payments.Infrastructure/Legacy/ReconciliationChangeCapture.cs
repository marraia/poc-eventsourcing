using Dapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Payments.Application.Abstractions;
using Payments.Infrastructure.MySql;
using Payments.Infrastructure.Payments;

namespace Payments.Infrastructure.Legacy;

/// <summary>
/// Captura do legado por RECONCILIAÇÃO: compara, em poucos SELECTs, a tabela payments com payment_streams
/// e registra cada divergência como evento. Não precisa de trigger, binlog nem permissão especial — só SELECT.
///
/// Limites (documentados): duas alterações do legado entre dois ciclos aparecem como uma só;
/// a data registrada é a da detecção; o autor é "sistema-legado" e não há motivo.
///
/// É uma implementação de <see cref="ILegacyChangeCapture"/>: pode ser trocada por CDC (binlog) ou
/// Google Datastream → Pub/Sub sem mudar o formato dos eventos nem o histórico.
/// </summary>
internal sealed class ReconciliationChangeCapture(
    MySqlConnectionFactory connections,
    LegacySynchronizer synchronizer,
    IOptions<LegacyCaptureOptions> options,
    ILogger<ReconciliationChangeCapture> logger) : ILegacyChangeCapture
{
    public async Task<LegacyCaptureResult> CaptureAsync(CancellationToken cancellationToken)
    {
        var batch = options.Value.BatchSize;
        var candidates = new List<Guid>();

        await using (var connection = await connections.OpenAsync(cancellationToken))
        {
            var baselineDone = await BaselineImporter.IsCompletedAsync(connection, cancellationToken);

            // 1) Alteradas (impressão digital diferente) ou recriadas pelo legado depois de excluídas.
            candidates.AddRange(await connection.QueryAsync<Guid>(new CommandDefinition($"""
                SELECT p.payment_id FROM payments p
                  JOIN payment_streams s ON s.stream_id = p.payment_id
                 WHERE s.status = 'deleted' OR NOT (s.row_hash <=> {PaymentsTable.RowHashSql("p")})
                 LIMIT {batch}
                """, cancellationToken: cancellationToken)));

            // 2) Apagadas pelo legado (stream ativo, linha não existe mais).
            candidates.AddRange(await connection.QueryAsync<Guid>(new CommandDefinition($"""
                SELECT s.stream_id FROM payment_streams s
                  LEFT JOIN payments p ON p.payment_id = s.stream_id
                 WHERE s.status = 'active' AND p.payment_id IS NULL
                 LIMIT {batch}
                """, cancellationToken: cancellationToken)));

            // 3) Incluídas pelo legado (linha sem stream). Antes da carga inicial, isso é trabalho do import.
            if (baselineDone)
                candidates.AddRange(await connection.QueryAsync<Guid>(new CommandDefinition($"""
                    SELECT p.payment_id FROM payments p
                      LEFT JOIN payment_streams s ON s.stream_id = p.payment_id
                     WHERE s.stream_id IS NULL
                     LIMIT {batch}
                    """, cancellationToken: cancellationToken)));
        }

        int recorded = 0, failed = 0;
        foreach (var paymentId in candidates.Distinct())
        {
            try
            {
                // Uma transação por pagamento: uma linha problemática não trava as demais.
                await using var connection = await connections.OpenAsync(cancellationToken);
                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                var (_, count) = await synchronizer.SynchronizeWithCountAsync(connection, transaction, paymentId, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                recorded += count;

                if (count > 0)
                    logger.LogInformation("Alteração fora do sistema registrada no histórico do pagamento {PaymentId}.", paymentId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Ex.: a API gravou ao mesmo tempo (conflito) ou o legado gravou um método desconhecido.
                // Fica para o próximo ciclo; o histórico não perde nada porque nada foi gravado.
                failed++;
                logger.LogWarning(ex, "Falha ao registrar alteração fora do sistema do pagamento {PaymentId}.", paymentId);
            }
        }

        return new LegacyCaptureResult(candidates.Distinct().Count(), recorded, failed);
    }
}
