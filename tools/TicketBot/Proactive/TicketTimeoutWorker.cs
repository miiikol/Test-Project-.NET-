using Microsoft.Extensions.Options;
using TicketBot.Options;

namespace TicketBot.Proactive;

/// <summary>
/// 周期性执行超时扫描。默认 Proactive:Enabled=false，不会主动打扰会话。
/// </summary>
public sealed class TicketTimeoutWorker(
    TicketTimeoutScanner scanner,
    IOptions<TicketBotOptions> options,
    ILogger<TicketTimeoutWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Proactive.Enabled)
        {
            logger.LogInformation("主动通知未启用（TicketBot:Proactive:Enabled=false）。");
            return;
        }

        var interval = TimeSpan.FromMinutes(Math.Max(1, options.Value.Proactive.ScanIntervalMinutes));
        using var timer = new PeriodicTimer(interval);

        try
        {
            do
            {
                try
                {
                    await scanner.ScanAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "超时扫描失败，下一轮将重试。");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // 正常停机。
        }
    }
}
