using Microsoft.Extensions.Options;
using PersonalizationService.src.PersonalizationService.Host.Services;

namespace PersonalizationService.src.PersonalizationService.Host.Services.Profile;

/// <summary>
/// Прогріває шлях GetProfile і GET prompt після старту (JIT, модель EF, з'єднання з БД), щоб перший запит
/// OutfitOfferService не впирався в його дедлайн 300 мс. Нічого не записує: випадковий користувач без подій.
/// </summary>
public sealed class ProfileWarmupService(IServiceScopeFactory scopeFactory, ILogger<ProfileWarmupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        try
        {
            using var scope = scopeFactory.CreateScope();
            var userId = Guid.NewGuid();
            await scope.ServiceProvider.GetRequiredService<ProfileService>().GetProfileAsync(userId, stoppingToken);
            await scope.ServiceProvider.GetRequiredService<PromptService>().GetPromptAsync(userId, stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Profile warmup skipped");
        }
    }
}
