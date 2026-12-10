using Microsoft.EntityFrameworkCore;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;

namespace PersonalizationService.Extentions;

public static class DbInitializationExtention
{
    /// <summary>
    /// Реєструє ініціалізацію БД під час старту хоста: схема → міграції → сід довідника тегів
    /// (за зразком UserService, але працює в усіх середовищах і чекає на БД).
    /// </summary>
    public static IServiceCollection AddPersonalizationDatabaseInitialization(this IServiceCollection services)
    {
        services.AddHostedService<PersonalizationDatabaseInitializer>();
        return services;
    }

    private sealed class PersonalizationDatabaseInitializer(
        IServiceProvider serviceProvider,
        ILogger<PersonalizationDatabaseInitializer> logger) : IHostedService
    {
        // БД у docker compose може піднятися пізніше за сервіс, тому чекаємо її, а не падаємо одразу
        private const int MaxAttempts = 30;
        private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    using var scope = serviceProvider.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<DataContext>();

                    // 1. Схема має існувати до міграцій: у ній лежить і таблиця історії міграцій
                    await db.Database.ExecuteSqlRawAsync($"CREATE SCHEMA IF NOT EXISTS {DataContext.Schema};", cancellationToken);
                    // 2. Міграції
                    await db.Database.MigrateAsync(cancellationToken);
                    // 3. Довідник тегів (ідемпотентно, у всіх середовищах)
                    await DatabaseSeeder.SeedAsync(db, cancellationToken);

                    logger.LogInformation("Database schema {Schema} is ready", DataContext.Schema);
                    return;
                }
                catch (Exception ex) when (attempt < MaxAttempts && !cancellationToken.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Database is not ready (attempt {Attempt} of {Max}), retrying", attempt, MaxAttempts);
                    await Task.Delay(RetryDelay, cancellationToken);
                }
            }
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
