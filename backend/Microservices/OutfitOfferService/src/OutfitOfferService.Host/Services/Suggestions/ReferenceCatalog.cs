using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;
using OutfitOfferService.src.OutfitOfferService.Repository.EfCore;
using OutfitOfferService.src.OutfitOfferService.Repository.EfCore.Entities;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;

/// <summary>
/// Схвалені еталони в пам'яті (фаза 4 плану: ~1000 образів ≈ 8 МБ ембедингів). Перечитування з БД раз на
/// <see cref="GapAnalysisOptions.CatalogCacheSeconds"/> або одразу після правки огляду через <see cref="Invalidate"/>.
/// </summary>
public sealed class ReferenceCatalog(
    IServiceScopeFactory scopes,
    TimeProvider time,
    IOptions<GapAnalysisOptions> options)
{
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private volatile IReadOnlyList<CatalogOutfit>? _cache;
    private DateTime _loadedAt;

    public async Task<IReadOnlyList<CatalogOutfit>> GetApprovedAsync(CancellationToken ct)
    {
        var cached = _cache;
        if (cached is not null && time.GetUtcNow().UtcDateTime - _loadedAt < TimeSpan.FromSeconds(options.Value.CatalogCacheSeconds))
        {
            return cached;
        }

        await _loadLock.WaitAsync(ct);
        try
        {
            // Повторна перевірка: інший запит міг уже перечитати кеш, поки ми чекали на замок
            cached = _cache;
            if (cached is not null && time.GetUtcNow().UtcDateTime - _loadedAt < TimeSpan.FromSeconds(options.Value.CatalogCacheSeconds))
            {
                return cached;
            }

            var loaded = await LoadAsync(ct);
            _cache = loaded;
            _loadedAt = time.GetUtcNow().UtcDateTime;
            return loaded;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    /// <summary>Скидає кеш; викликається після кожної зміни огляду, що може змінити набір Approved-еталонів.</summary>
    public void Invalidate() => _cache = null;

    private async Task<IReadOnlyList<CatalogOutfit>> LoadAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DataContext>();

        var outfits = await db.ReferenceOutfits
            .AsNoTracking()
            .Where(o => o.Status == ReferenceOutfitStatus.Approved)
            .Include(o => o.Photo)
            .Include(o => o.Items)
            .ToListAsync(ct);

        return outfits.Select(o => new CatalogOutfit(
            o.Id,
            o.PhotoId,
            o.Photo.BigImage,
            o.Photo.Width,
            o.Photo.Height,
            o.EmbeddingModel,
            o.Items.Select(i => new CatalogItem(
                i.Id,
                i.Slot,
                i.AttributeType ?? 0,
                i.AttributeSeason ?? 0,
                i.AttributePattern ?? 0,
                i.AttributeMaterial ?? 0,
                i.ColorMain,
                i.ColorSecond,
                new PhotoBox(i.BoxX1, i.BoxY1, i.BoxX2, i.BoxY2),
                // Нормуємо один раз: косинус і бонус схожості тоді рахуються скалярним добутком
                Vectors.Normalize(i.Embedding))).ToList())).ToList();
    }
}
