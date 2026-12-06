using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using OutfitOfferService.src.OutfitOfferService.Common.Interfaces;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.PurchaseCheck;

/// <summary>
/// Результат розбору фото кандидата в пам'яті за (userId, SHA-256 фото). Фото й ембединг ніде не зберігаються,
/// окрім цього кешу на <see cref="PurchaseCheckOptions.CacheMinutes"/>; у логи їх не пишемо. Виправлення типу
/// користувачем накладається поверх кешу, бо воно не потребує повторного виклику Parse.
/// </summary>
public sealed class CandidateAnalysisCache(
    IMemoryCache cache,
    IClothingPhotoAnalyzer analyzer,
    IOptions<PurchaseCheckOptions> options)
{
    public sealed record Entry(string Hash, ClothingPhotoAnalysis Analysis, bool FromCache);

    public static string HashOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    public async Task<Entry> GetOrAnalyzeAsync(Guid userId, byte[] bytes, CancellationToken ct)
    {
        var hash = HashOf(bytes);
        var key = $"purchase-check:{userId:N}:{hash}";

        if (cache.TryGetValue(key, out ClothingPhotoAnalysis? cached) && cached is not null)
        {
            return new Entry(hash, cached, true);
        }

        var analysis = await analyzer.AnalyzeAsync(bytes, ct);
        if (analysis.Success)
        {
            // Невдалі розбори не кешуємо: Parse міг бути недоступний або перевантажений тимчасово
            cache.Set(key, analysis, TimeSpan.FromMinutes(options.Value.CacheMinutes));
        }

        return new Entry(hash, analysis, false);
    }
}
