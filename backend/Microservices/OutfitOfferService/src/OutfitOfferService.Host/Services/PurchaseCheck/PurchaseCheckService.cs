using Microsoft.Extensions.Options;
using OutfitOfferService.src.OutfitOfferService.Common.Interfaces;
using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;
using OutfitOfferService.src.OutfitOfferService.Host.Services.OutfitGeneration;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.PurchaseCheck;

public enum PurchaseCheckStatus
{
    Ok,
    /// <summary>Parse не знайшов одяг на фото.</summary>
    NoClothingFound,
    /// <summary>Тип не мапиться в слот: користувач має обрати тип вручну.</summary>
    UnknownType,
    /// <summary>Аксесуар: у вільний пул образів аксесуари не потрапляють (друга ітерація).</summary>
    UnsupportedSlot,
    /// <summary>У гардеробі немає речей інших слотів, з якими можна скласти образ.</summary>
    WardrobeTooSmall,
}

public sealed record PurchaseCheckCommand
{
    public required Guid UserId { get; init; }
    public required byte[] Photo { get; init; }

    /// <summary>Виправлення типу користувачем: пропускає тип із Parse.</summary>
    public int? AttributeTypeOverride { get; init; }

    /// <summary>Прибрати з гардероба речі, що перевіряються (leave-one-out для калібрування).</summary>
    public IReadOnlyCollection<Guid> ExcludeItemIds { get; init; } = [];
}

public sealed record SimilarItem(WardrobeItem Item, double Similarity);

/// <summary>Образ-еталон, відсутню річ якого закрив би кандидат.</summary>
public sealed record ClosedGap(CatalogOutfit Reference, CatalogItem Missing, double Similarity);

public sealed record CandidateOutfit(ScoredOutfit Outfit, int Rank);

public sealed record PurchaseStats(int EnteringTop, int TopK, int SameSlotItems, IReadOnlyList<OutfitSlot> PartnerSlots);

public sealed record PurchaseCheckResult(
    PurchaseCheckStatus Status,
    Guid CandidateItemId,
    WardrobeItem? Candidate,
    OutfitSlot Slot,
    float Confidence,
    IReadOnlyList<SimilarItem> Duplicates,
    IReadOnlyList<ClosedGap> ClosesGaps,
    IReadOnlyList<CandidateOutfit> Outfits,
    PurchaseStats Stats,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Перевірка потенційної покупки (FR-6): кандидат стає віртуальною річчю, і ті самі обмеження та скорер, що й у видачі
/// образів, порівнюють топ образів з ним і без нього. Лише факти: ні вердикту, ні абсолютного скору (зсув доменів,
/// див. <see cref="GapSuggestionService"/>), порівняння тільки всередині одного запиту.
/// </summary>
public sealed class PurchaseCheckService(
    CandidateAnalysisCache analysisCache,
    IWardrobeProvider wardrobeProvider,
    ISlotResolver slotResolver,
    IOutfitOfferOrchestrator orchestrator,
    ReferenceCatalog catalog,
    IOptions<PurchaseCheckOptions> options,
    IOptions<GapAnalysisOptions> gapOptions,
    IOptions<OutfitGenerationOptions> generationOptions)
{
    private static readonly OutfitSlot[] OutfitSlots =
        [OutfitSlot.Top, OutfitSlot.Outerwear, OutfitSlot.Bottom, OutfitSlot.FullBody, OutfitSlot.Shoes];

    public async Task<PurchaseCheckResult> CheckAsync(PurchaseCheckCommand command, CancellationToken ct)
    {
        var settings = options.Value;
        var warnings = new List<string>();

        var analysisTask = analysisCache.GetOrAnalyzeAsync(command.UserId, command.Photo, ct);
        var wardrobeTask = wardrobeProvider.GetWardrobeAsync(command.UserId, onlyFavorite: false, ct);
        await Task.WhenAll(analysisTask, wardrobeTask);

        var entry = analysisTask.Result;
        var analysis = entry.Analysis;
        var candidateId = entry.CandidateId;

        if (!analysis.Success)
        {
            return Fail(PurchaseCheckStatus.NoClothingFound, candidateId, null, OutfitSlot.Unknown, 0);
        }

        var type = command.AttributeTypeOverride ?? analysis.AttributeType;
        var slot = slotResolver.Resolve(type);
        var candidate = new WardrobeItem
        {
            // Id із хешу фото, щоб ключ образу (OutfitKey) був стабільним між повторами
            Id = candidateId,
            Name = "Candidate",
            AttributeType = type,
            AttributeSeason = analysis.AttributeSeason,
            AttributePattern = analysis.AttributePattern,
            AttributeMaterial = analysis.AttributeMaterial,
            ColorMain = analysis.ColorMain,
            ColorSecond = analysis.ColorSecond,
            VisualEmbedding = analysis.Embedding,
            EmbeddingModel = analysis.EmbeddingModel,
            IsVirtual = true,
        };

        if (slot == OutfitSlot.Unknown)
        {
            return Fail(PurchaseCheckStatus.UnknownType, candidateId, candidate, slot, analysis.Confidence);
        }
        if (slot == OutfitSlot.Accessory)
        {
            return Fail(PurchaseCheckStatus.UnsupportedSlot, candidateId, candidate, slot, analysis.Confidence);
        }

        var excluded = command.ExcludeItemIds.ToHashSet();
        var loadedWardrobe = wardrobeTask.Result;
        var wardrobe = loadedWardrobe.Where(i => !excluded.Contains(i.Id)).ToList();

        var partnerSlots = OutfitSlots
            .Where(s => s != slot && wardrobe.Any(i => slotResolver.Resolve(i.AttributeType) == s))
            .ToList();
        var sameSlotItems = wardrobe.Count(i => slotResolver.Resolve(i.AttributeType) == slot);
        if (partnerSlots.Count == 0)
        {
            return Fail(PurchaseCheckStatus.WardrobeTooSmall, candidateId, candidate, slot, analysis.Confidence,
                new PurchaseStats(0, 0, sameSlotItems, partnerSlots));
        }

        AddWardrobeWarnings(wardrobe, candidate, warnings);

        var topK = Math.Clamp(settings.TopK, 1, generationOptions.Value.MaxTopN);
        var season = analysis.AttributeSeason is >= 1 and <= SeasonCalculator.PhaseCount ? analysis.AttributeSeason : (int?)null;

        // Послідовно, а не паралельно: scoped-контекст персоналізації один на запит, і друга генерація зняла б профіль першої
        var baseline = await GenerateAsync(command.UserId, topK, season, excluded, loadedWardrobe, [], ct);
        var withCandidate = await GenerateAsync(command.UserId, topK, season, excluded, loadedWardrobe, [candidate], ct);

        // Попередження лише з прогону з кандидатом: у baseline гардероб неповний саме тим, що додає кандидат, тож
        // «No outfit could be composed» чи «No suitable shoes» там оманливі, коли кандидат закриває цю прогалину.
        // Baseline не має Errors: вони можливі лише через Include, якого перевірка покупки не передає.
        warnings.AddRange(withCandidate.Warnings
            .Where(w => !w.StartsWith("No coordinates provided", StringComparison.Ordinal))
            .Distinct());
        warnings.AddRange(withCandidate.Errors.Distinct());

        var merged = MergeRanked(baseline.Outfits, withCandidate.Outfits);
        var withCandidateOutfits = merged
            .Where(r => r.Outfit.Items.Any(i => i.Item.Id == candidateId))
            .ToList();

        var stats = new PurchaseStats(
            withCandidateOutfits.Count(o => o.Rank <= topK), topK, sameSlotItems, partnerSlots);

        var gaps = await FindClosedGapsAsync(wardrobe, candidate, slot, ct);

        return new PurchaseCheckResult(
            PurchaseCheckStatus.Ok, candidateId, candidate, slot, analysis.Confidence,
            FindSimilar(wardrobe, candidate, slot),
            gaps,
            withCandidateOutfits.Take(settings.MaxOutfits).ToList(),
            stats,
            warnings);

        PurchaseCheckResult Fail(PurchaseCheckStatus status, Guid id, WardrobeItem? item, OutfitSlot s, float confidence,
            PurchaseStats? statsOverride = null) =>
            new(status, id, item, s, confidence, [], [], [],
                statsOverride ?? new PurchaseStats(0, 0, 0, []), warnings);
    }

    private Task<OfferResult> GenerateAsync(
        Guid userId, int topN, int? season, IReadOnlyCollection<Guid> excluded, IReadOnlyList<WardrobeItem> wardrobe,
        IReadOnlyCollection<WardrobeItem> extra, CancellationToken ct) =>
        orchestrator.GenerateAsync(new GenerateOfferCommand
        {
            UserId = userId,
            TopN = topN,
            ExcludeItemIds = excluded,
            PreloadedWardrobe = wardrobe,
            ExtraItems = extra,
            SeasonPhaseOverride = season,
        }, ct);

    /// <summary>
    /// Об'єднаний список образів без кандидата й з ним, за спаданням скору, без повторів (образи без кандидата є в обох
    /// прогонах). Місце в цьому списку це і є «ранг» образу з кандидатом.
    /// </summary>
    private static List<CandidateOutfit> MergeRanked(IReadOnlyList<ScoredOutfit> baseline, IReadOnlyList<ScoredOutfit> withCandidate)
    {
        var byKey = new Dictionary<string, ScoredOutfit>();
        foreach (var outfit in baseline.Concat(withCandidate))
        {
            byKey.TryAdd(OutfitKey.Compute(outfit.Items.Select(i => i.Item.Id)), outfit);
        }

        return byKey.Values
            .OrderByDescending(o => o.Score.FinalScore)
            .Select((o, index) => new CandidateOutfit(o, index + 1))
            .ToList();
    }

    private List<SimilarItem> FindSimilar(IReadOnlyList<WardrobeItem> wardrobe, WardrobeItem candidate, OutfitSlot slot) =>
        wardrobe
            .Where(i => i.VisualEmbedding.Length > 0
                        && i.EmbeddingModel == candidate.EmbeddingModel
                        && slotResolver.Resolve(i.AttributeType) == slot)
            .Select(i => new SimilarItem(i, GapAnalyzer.Cosine(i.VisualEmbedding, candidate.VisualEmbedding)))
            .Where(s => s.Similarity >= options.Value.DuplicateThreshold)
            .OrderByDescending(s => s.Similarity)
            .Take(options.Value.MaxDuplicates)
            .ToList();

    private async Task<List<ClosedGap>> FindClosedGapsAsync(
        IReadOnlyList<WardrobeItem> wardrobe, WardrobeItem candidate, OutfitSlot slot, CancellationToken ct)
    {
        var references = await catalog.GetApprovedAsync(ct);
        var settings = gapOptions.Value;
        var gaps = new List<ClosedGap>();

        foreach (var gap in GapAnalyzer.Find(wardrobe, references, slotResolver.Resolve, settings))
        {
            if (gap.Reference.EmbeddingModel != candidate.EmbeddingModel)
            {
                continue;
            }

            var best = gap.Missing
                .Where(m => m.Slot == slot)
                .Select(m => new ClosedGap(gap.Reference, m, GapAnalyzer.Cosine(candidate.VisualEmbedding, m.Embedding)))
                .Where(g => g.Similarity >= settings.MatchThreshold)
                .OrderByDescending(g => g.Similarity)
                .FirstOrDefault();
            if (best is not null)
            {
                gaps.Add(best);
            }
        }

        return gaps.OrderByDescending(g => g.Similarity).Take(options.Value.MaxClosedGaps).ToList();
    }

    private static void AddWardrobeWarnings(IReadOnlyList<WardrobeItem> wardrobe, WardrobeItem candidate, List<string> warnings)
    {
        var withoutEmbedding = wardrobe.Count(i => i.VisualEmbedding.Length == 0);
        if (withoutEmbedding > 0)
        {
            warnings.Add($"{withoutEmbedding} of {wardrobe.Count} wardrobe items have no visual embedding yet and are not compared with the candidate.");
        }

        var otherModel = wardrobe.Count(i => i.VisualEmbedding.Length > 0 && i.EmbeddingModel != candidate.EmbeddingModel);
        if (otherModel > 0)
        {
            warnings.Add($"{otherModel} wardrobe items use a different embedding model than the candidate; they are scored by attributes only.");
        }
    }
}
