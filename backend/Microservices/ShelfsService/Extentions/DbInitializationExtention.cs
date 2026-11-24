using Microsoft.EntityFrameworkCore;
using ShelfsService.src.ShelfsService.Repository.EfCore;

namespace ShelfsService.Extentions;

public static class DbInitializationExtention
{
    private const int ConnectAttempts = 30;
    private static readonly TimeSpan ConnectRetryDelay = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Готує БД до роботи: схема → міграції → сідер.
    /// Викликається в Program.cs ДО UseShelfsInfrastucture: AttributeResolver (singleton) читає довідники з БД у конструкторі,
    /// а резолвиться він уже в UseFastEndpoints, тобто раніше за будь-який IHostedService.
    /// Працює в усіх середовищах: у контейнері (Production) схеми та довідників спочатку немає.
    /// </summary>
    public static async Task InitializeShelfDatabaseAsync(this WebApplication app, CancellationToken ct = default)
    {
        using var scope = app.Services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("ShelfDatabaseInitializer");
        var db = scope.ServiceProvider.GetRequiredService<ShelfsDataContext>();

        // Postgres у docker-compose стартує паралельно з сервісом і ще може не приймати з'єднання
        await WaitForDatabaseAsync(db, logger, ct);

        // 1. Схема має існувати ДО міграцій: таблиця __EFMigrationsHistory теж лежить у ній
        await db.Database.ExecuteSqlRawAsync("CREATE SCHEMA IF NOT EXISTS shelf_service;", ct);

        // 2. Міграції
        await db.Database.MigrateAsync(ct);

        // 3. Довідники — завжди, демо-дані — лише в Development
        await DatabaseSeeder.SeedAsync(db, includeDemoData: app.Environment.IsDevelopment(), ct);

        logger.LogInformation("Shelf database is ready (schema, migrations, seed)");
    }

    private static async Task WaitForDatabaseAsync(ShelfsDataContext db, ILogger logger, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= ConnectAttempts; attempt++)
        {
            if (await db.Database.CanConnectAsync(ct))
                return;

            logger.LogWarning("Database is not reachable yet (attempt {Attempt}/{Max}), retrying in {Delay}s",
                attempt, ConnectAttempts, ConnectRetryDelay.TotalSeconds);
            await Task.Delay(ConnectRetryDelay, ct);
        }

        throw new InvalidOperationException(
            $"Database is not reachable after {ConnectAttempts} attempts; check ConnectionStrings:ShelfDbConnection");
    }
}
