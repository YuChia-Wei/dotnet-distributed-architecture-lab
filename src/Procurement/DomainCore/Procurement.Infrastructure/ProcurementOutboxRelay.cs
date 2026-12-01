using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Procurement.Infrastructure;

/// <summary>定期啟動採購收貨寄件匣的批次交付。</summary>
public sealed class ProcurementOutboxRelay(ProcurementOutboxBatch batch,
    ILogger<ProcurementOutboxRelay> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RelayBatchAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { logger.LogError(exception, "Procurement outbox batch failed."); }
            try { await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    /// <summary>執行一批待交付的收貨事件。</summary>
    public Task<int> RelayBatchAsync(CancellationToken cancellationToken)
        => batch.RelayBatchAsync(cancellationToken);
}
