using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Payments.Application.Abstractions;

namespace Payments.Infrastructure.Legacy;

/// <summary>
/// Roda em segundo plano: faz a carga inicial (se configurado) e depois a reconciliação a cada N segundos.
/// Em produção pode ser um processo separado da API (mesmo código, outro host).
/// </summary>
internal sealed class LegacyCaptureWorker(
    IBaselineImporter importer,
    ILegacyChangeCapture capture,
    IOptions<LegacyCaptureOptions> options,
    ILogger<LegacyCaptureWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
            return;

        if (settings.AutoImportBaseline)
            await RunSafelyAsync(() => importer.ImportAsync(stoppingToken), "carga inicial");

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, settings.IntervalSeconds)));
        do
        {
            await RunSafelyAsync(() => capture.CaptureAsync(stoppingToken), "reconciliação");
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunSafelyAsync<T>(Func<Task<T>> action, string name)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Falha na {Name} do legado; nova tentativa no próximo ciclo.", name);
        }
    }
}
