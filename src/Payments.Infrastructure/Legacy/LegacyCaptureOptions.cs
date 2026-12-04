namespace Payments.Infrastructure.Legacy;

public sealed class LegacyCaptureOptions
{
    public const string SectionName = "LegacyCapture";

    /// <summary>Liga a reconciliação periódica (captura do que o legado grava direto em payments).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Intervalo entre reconciliações. Define o atraso máximo para uma mudança do legado entrar no histórico.</summary>
    public int IntervalSeconds { get; set; } = 10;

    /// <summary>Na inicialização, importa (PaymentImported) as linhas de payments que ainda não têm histórico.</summary>
    public bool AutoImportBaseline { get; set; } = true;

    /// <summary>Máximo de pagamentos verificados por ciclo, para não segurar o banco.</summary>
    public int BatchSize { get; set; } = 500;
}

/// <summary>Autores registrados nos eventos que não vêm de um usuário da API.</summary>
public static class SystemActors
{
    public const string LegacySystem = "sistema-legado";
    public const string BaselineImport = "carga-inicial";
}
