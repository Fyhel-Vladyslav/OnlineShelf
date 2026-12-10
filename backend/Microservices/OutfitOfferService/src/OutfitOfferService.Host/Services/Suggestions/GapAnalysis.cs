using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;

public sealed class GapAnalysisOptions
{
    public const string SectionName = "GapAnalysis";

    /// <summary>
    /// Мінімальна косинусна схожість, за якої річ гардероба вважається тією самою, що річ еталону.
    /// Значення 0.60 не каліброване: на даних розвідки (фото з магазину проти кропів з людей) медіана найкращого
    /// збігу 0.60, а при 0.80 порад немає взагалі. Перевірити вручну на гардеробі дизайнера (фаза 4).
    /// </summary>
    public double MatchThreshold { get; set; } = 0.60;

    /// <summary>Скільки речей еталону мають збігтися з гардеробом, щоб образ уважався «схожим» на наявний.</summary>
    public int MinMatchedItems { get; set; } = 2;

    /// <summary>Скільки речей можна запропонувати докупити в одному образі.</summary>
    public int MaxMissingItems { get; set; } = 2;

    public int DefaultTopN { get; set; } = 5;
    public int MaxTopN { get; set; } = 20;

    /// <summary>Скільки кандидатів віддаємо скорерові моделі; решта відкидається без оцінки.</summary>
    public int MaxCandidatesToScore { get; set; } = 50;

    /// <summary>
    /// Як довго тримати кеш еталонів у пам'яті до перечитування з БД. Кеш використовують також генерація образів,
    /// тож перечитування не має падати в запит користувача часто; після правок огляду кеш скидається одразу.
    /// </summary>
    public int CatalogCacheSeconds { get; set; } = 300;
}

/// <summary>Річ гардероба, що збіглася з річчю еталону.</summary>
public sealed record MatchedItem(WardrobeItem Item, CatalogItem Reference, double Similarity);

/// <summary>Кандидат: еталон, речі гардероба, що збіглися, і речі еталону, яких бракує.</summary>
public sealed record GapCandidate(
    CatalogOutfit Reference,
    IReadOnlyList<MatchedItem> Matched,
    IReadOnlyList<CatalogItem> Missing)
{
    public double MeanSimilarity => Matched.Count == 0 ? 0 : Matched.Average(m => m.Similarity);
}

/// <summary>
/// Пошук прогалин: для кожного еталону речі гардероба зіставляються зі слотами жадібно за схожістю.
/// Без скорера й без БД, тому тестується окремо.
/// </summary>
public static class GapAnalyzer
{
    public static IReadOnlyList<GapCandidate> Find(
        IReadOnlyList<WardrobeItem> wardrobe,
        IReadOnlyList<CatalogOutfit> catalog,
        Func<int, OutfitSlot> slotOf,
        GapAnalysisOptions options)
    {
        var candidates = new List<GapCandidate>();

        foreach (var reference in catalog)
        {
            // Ембединги різних моделей не порівнюються, як і в плані
            var usable = wardrobe
                .Where(w => w.VisualEmbedding.Length > 0 && w.EmbeddingModel == reference.EmbeddingModel)
                .ToList();
            if (usable.Count == 0)
            {
                continue;
            }

            var used = new HashSet<Guid>();
            var matched = new List<MatchedItem>();
            var missing = new List<CatalogItem>();

            foreach (var referenceItem in reference.Items.OrderBy(i => i.Slot))
            {
                MatchedItem? best = null;
                foreach (var candidate in usable)
                {
                    if (used.Contains(candidate.Id) || slotOf(candidate.AttributeType) != referenceItem.Slot)
                    {
                        continue;
                    }

                    var similarity = Cosine(candidate.VisualEmbedding, referenceItem.Embedding);
                    if (similarity >= options.MatchThreshold && (best is null || similarity > best.Similarity))
                    {
                        best = new MatchedItem(candidate, referenceItem, similarity);
                    }
                }

                if (best is null)
                {
                    missing.Add(referenceItem);
                }
                else
                {
                    matched.Add(best);
                    used.Add(best.Item.Id);
                }
            }

            if (matched.Count >= options.MinMatchedItems
                && missing.Count >= 1
                && missing.Count <= options.MaxMissingItems)
            {
                candidates.Add(new GapCandidate(reference, matched, missing));
            }
        }

        return candidates;
    }

    /// <summary>Косинусна схожість; нормування не потрібне, бо порівнюються напрямки векторів.</summary>
    public static double Cosine(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        if (a.Length != b.Length || a.Length == 0)
        {
            return 0;
        }

        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        return normA == 0 || normB == 0 ? 0 : dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }
}
