using SharePlate.Application.Abstractions;
using SharePlate.Application.Matching;
using SharePlate.Application.Services;

namespace SharePlate.Api.Workers;

/// <summary>
/// Consumer of the matching queue. Runs the AI agent for each new donation in the background,
/// retrying up to 3 times with a growing delay if something fails (e.g. AI or DB hiccup).
/// </summary>
public sealed class MatchingWorker(IMatchingQueueReader queue, IServiceScopeFactory scopes, ILogger<MatchingWorker> logger) : BackgroundService
{
    private const int MaxAttempts = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var donationId in queue.ReadAllAsync(stoppingToken))
        {
            for (int attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                try
                {
                    using var scope = scopes.CreateScope(); // fresh DbContext per job
                    var matching = scope.ServiceProvider.GetRequiredService<MatchingService>();
                    await matching.MatchAsync(donationId, stoppingToken);
                    break;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Matching attempt {Attempt} failed for {DonationId}", attempt, donationId);
                    if (attempt < MaxAttempts) await Task.Delay(TimeSpan.FromSeconds(2 * attempt), stoppingToken);
                }
            }
        }
    }
}

/// <summary>Every minute, marks open donations past their expiry time as Expired.</summary>
public sealed class ExpiryWorker(IServiceScopeFactory scopes, ILogger<ExpiryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                int n = await scope.ServiceProvider.GetRequiredService<DonationService>().ExpireDueAsync(stoppingToken);
                if (n > 0) logger.LogInformation("Expired {Count} donations", n);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Expiry sweep failed");
            }
        }
    }
}
