namespace Payments.Application.Abstractions;

public sealed record LegacyCaptureResult(int Inspected, int Recorded, int Failed);

public sealed record BaselineImportResult(int Imported, bool AlreadyCompleted);

/// <summary>
/// Registra como eventos as alterações feitas DIRETO na tabela payments, fora da API (processos legados).
/// Implementação atual: reconciliação periódica. Pontos de troca futuros: CDC pelo binlog
/// ou Google Datastream → Pub/Sub. O formato dos eventos é o mesmo em qualquer implementação.
/// </summary>
public interface ILegacyChangeCapture
{
    Task<LegacyCaptureResult> CaptureAsync(CancellationToken cancellationToken);
}

/// <summary>Carga inicial: gera PaymentImported para cada linha de payments que ainda não tem histórico.</summary>
public interface IBaselineImporter
{
    Task<BaselineImportResult> ImportAsync(CancellationToken cancellationToken);
}
