using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;
using PersonalizationService.src.PersonalizationService.Repository.EfCore.Entities;

namespace PersonalizationService.src.PersonalizationService.Host.Services;

public sealed record TryResult(Guid EventId, bool Duplicate);

/// <summary>Зберігає подію «Спробую» ідемпотентно за парою (користувач, generationId, вибраний образ).</summary>
public sealed class TryEventService(DataContext db, TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Запит має бути вже перевірений <see cref="TrySnapshotValidator"/>.</summary>
    public async Task<TryResult> RecordAsync(RecordTryRequest request, CancellationToken ct)
    {
        var existing = await FindAsync(request, ct);
        if (existing is not null)
        {
            return new TryResult(existing.Value, Duplicate: true);
        }

        var normalized = TrySnapshotValidator.Normalize(request);
        var chosen = normalized.Outfits.First(o => o.OutfitKey == normalized.ChosenOutfitKey);

        var entity = new TryEvent
        {
            Id = Guid.NewGuid(),
            UserId = normalized.UserId,
            GenerationId = normalized.GenerationId,
            ChosenOutfitKey = normalized.ChosenOutfitKey,
            ChosenPosition = chosen.Position,
            ScorerVersion = normalized.ScorerVersion,
            Shown = JsonSerializer.Serialize(normalized.Outfits, Json),
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime,
        };

        db.TryEvents.Add(entity);
        try
        {
            await db.SaveChangesAsync(ct);
            return new TryResult(entity.Id, Duplicate: false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Гонка: паралельний запит із тією самою парою встиг раніше за перевірку вище
            db.Entry(entity).State = EntityState.Detached;
            var winner = await FindAsync(request, ct)
                ?? throw new InvalidOperationException("Try event vanished after a unique violation.", ex);
            return new TryResult(winner, Duplicate: true);
        }
    }

    private async Task<Guid?> FindAsync(RecordTryRequest request, CancellationToken ct) =>
        await db.TryEvents
            .AsNoTracking()
            .Where(e => e.UserId == request.UserId
                        && e.GenerationId == request.GenerationId
                        && e.ChosenOutfitKey == request.ChosenOutfitKey)
            .Select(e => (Guid?)e.Id)
            .FirstOrDefaultAsync(ct);
}
