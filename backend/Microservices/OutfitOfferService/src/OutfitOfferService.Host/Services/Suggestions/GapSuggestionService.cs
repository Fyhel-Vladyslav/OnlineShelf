using Microsoft.Extensions.Options;
using OutfitOfferService.src.OutfitOfferService.Common.Interfaces;
using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;
using OutfitOfferService.src.OutfitOfferService.Host.Services.OutfitGeneration;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;

public sealed record GapSuggestion(
    CatalogOutfit Reference,
    IReadOnlyList<MatchedItem> Matched,
    IReadOnlyList<CatalogItem> Missing,
    double ModelScore);

public sealed record GapSuggestionResult(IReadOnlyList<GapSuggestion> Suggestions, IReadOnlyList<string> Warnings);

/// <summary>
/// Gap Analysis: які речі бракує гардеробу, щоб наблизитися до схвалених еталонних образів.
/// Ранжування: спочатку образи з меншою кількістю відсутніх речей, усередині групи — за скором моделі.
/// Модель лише сортує, абсолютний скор у поради не виводиться: фаза 0 дала AUC 0.722 на test (ІД 0.710–0.732),
/// але B3 − A1 = +0.087 показує зсув доменів, тож абсолютні значення не порівнювані з гардеробом.
/// </summary>
public sealed class GapSuggestionService(
    IWardrobeProvider wardrobeProvider,
    ReferenceCatalog catalog,
    ISlotResolver slotResolver,
    IOutfitScorer scorer,
    IOptions<GapAnalysisOptions> options)
{
    public async Task<GapSuggestionResult> SuggestAsync(Guid userId, int topN, CancellationToken ct)
    {
        var settings = options.Value;
        var warnings = new List<string>();

        var wardrobe = await wardrobeProvider.GetWardrobeAsync(userId, onlyFavorite: false, ct);
        var references = await catalog.GetApprovedAsync(ct);

        if (references.Count == 0)
        {
            warnings.Add("No approved reference outfits yet: the designer has not accepted any reference outfits.");
            return new GapSuggestionResult([], warnings);
        }

        var withoutEmbedding = wardrobe.Count(i => i.VisualEmbedding.Length == 0);
        if (withoutEmbedding > 0)
        {
            warnings.Add($"{withoutEmbedding} of {wardrobe.Count} items have no visual embedding yet and are not matched.");
        }

        var candidates = GapAnalyzer.Find(wardrobe, references, slotResolver.Resolve, settings);
        var shortlist = candidates
            .OrderBy(c => c.Missing.Count)
            .ThenByDescending(c => c.MeanSimilarity)
            .Take(settings.MaxCandidatesToScore)
            .ToList();

        if (shortlist.Count == 0)
        {
            return new GapSuggestionResult([], warnings);
        }

        var scores = await scorer.ScoreAsync(shortlist.Select(BuildOutfit).ToList(), ct);

        var suggestions = shortlist
            .Zip(scores, (candidate, score) => (candidate, score: score.FinalScore))
            .OrderBy(x => x.candidate.Missing.Count)
            .ThenByDescending(x => x.score)
            .Select(x => new GapSuggestion(x.candidate.Reference, x.candidate.Matched, x.candidate.Missing, x.score))
            .DistinctBy(DedupKey)
            .Take(Math.Clamp(topN, 1, settings.MaxTopN))
            .ToList();

        return new GapSuggestionResult(suggestions, warnings);
    }

    /// <summary>Образ-кандидат для скорера: речі гардероба, що збіглися, плюс віртуальні речі еталону, яких бракує.</summary>
    private static IReadOnlyList<WardrobeItem> BuildOutfit(GapCandidate candidate)
    {
        var outfit = new List<WardrobeItem>(candidate.Matched.Count + candidate.Missing.Count);
        outfit.AddRange(candidate.Matched.Select(m => m.Item));

        foreach (var missing in candidate.Missing)
        {
            outfit.Add(new WardrobeItem
            {
                // Id речі еталону, а не випадковий: ключ образу (OutfitKey) для «Спробую» має бути стабільним
                Id = missing.Id,
                Name = $"Virtual {missing.Slot}",
                AttributeType = missing.AttributeType,
                AttributeSeason = missing.AttributeSeason,
                AttributePattern = missing.AttributePattern,
                AttributeMaterial = missing.AttributeMaterial,
                ColorMain = missing.ColorMain,
                ColorSecond = missing.ColorSecond,
                VisualEmbedding = missing.Embedding,
                EmbeddingModel = candidate.Reference.EmbeddingModel,
                IsVirtual = true,
            });
        }

        return outfit;
    }

    /// <summary>Однакові поради з різних еталонів (ті самі речі гардероба і та сама відсутня річ) показуємо один раз.</summary>
    private static string DedupKey(GapSuggestion s) =>
        string.Join(",", s.Matched.Select(m => m.Item.Id).OrderBy(id => id))
        + "|"
        + string.Join(",", s.Missing.Select(m => $"{m.Slot}:{m.AttributeType}").OrderBy(k => k));
}
