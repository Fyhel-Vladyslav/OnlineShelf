using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OutfitOfferService.src.OutfitOfferService.Common.Interfaces;
using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Host.Features.Services;
using OutfitOfferService.src.OutfitOfferService.Host.Services.OutfitGeneration;
using OutfitOfferService.src.OutfitOfferService.Host.Services.PurchaseCheck;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;
using OutfitOfferService.src.OutfitOfferService.Repository.EfCore;
using static OutfitOfferService.Tests.TestData;

namespace OutfitOfferService.Tests;

public class PurchaseCheckServiceTests
{
    private const string Model = "test-model";
    private static readonly byte[] Photo = [1, 2, 3, 4, 5];

    private sealed class FakeWardrobe(params WardrobeItem[] items) : IWardrobeProvider
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyList<WardrobeItem>> GetWardrobeAsync(Guid userId, bool onlyFavorite, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<WardrobeItem>>(items.ToList());
        }
    }

    private sealed class FakeWeather : IWeatherService
    {
        public Task<WeatherSnapshot> GetCurrentWeatherAsync(double lat, double lon, CancellationToken ct = default) =>
            throw new HttpRequestException("not used");
    }

    private sealed class FixedTime(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
    }

    private sealed class FakeAnalyzer(ClothingPhotoAnalysis analysis) : IClothingPhotoAnalyzer
    {
        public int Calls { get; private set; }

        public Task<ClothingPhotoAnalysis> AnalyzeAsync(byte[] imageBytes, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(analysis);
        }
    }

    /// <summary>Скор 0.9 для образів із кандидатом і 0.5 для решти: кандидат гарантовано витісняє наявні образи.</summary>
    private sealed class CandidateBoostScorer(Guid candidateId, double boost = 0.9) : IOutfitScorer
    {
        public Task<IReadOnlyList<OutfitScore>> ScoreAsync(
            IReadOnlyList<IReadOnlyList<WardrobeItem>> outfits, CancellationToken ct = default)
        {
            IReadOnlyList<OutfitScore> scores = outfits
                .Select(o =>
                {
                    var score = o.Any(i => i.Id == candidateId) ? boost : 0.5;
                    return new OutfitScore(score, score, 1, new Dictionary<string, double>(), []);
                })
                .ToList();
            return Task.FromResult(scores);
        }
    }

    private static ClothingPhotoAnalysis Analysis(int type = Types.Shirt, bool success = true, int season = 0) => new(
        success, success ? null : "no clothing", type, season, 0, 0, "#112233", string.Empty, 0.7f, [0.1f, 0.2f], Model);

    private sealed record Fixture(PurchaseCheckService Service, FakeAnalyzer Analyzer, Guid CandidateId, FakeWardrobe Wardrobe);

    private static Fixture Create(ClothingPhotoAnalysis analysis, params WardrobeItem[] wardrobe)
    {
        var generation = Wrap(Options());
        var candidateId = CandidateAnalysisCache.IdOf(Photo);
        var wardrobeProvider = new FakeWardrobe(wardrobe);

        var orchestrator = new OutfitOfferOrchestrator(
            wardrobeProvider,
            new FakeWeather(),
            Filter(),
            new BeamSearchOutfitGenerator(new CandidateBoostScorer(candidateId), generation),
            generation,
            new FixedTime(new DateTime(2026, 7, 15)),
            NullLogger<OutfitOfferOrchestrator>.Instance);

        var analyzer = new FakeAnalyzer(analysis);
        var purchaseOptions = Microsoft.Extensions.Options.Options.Create(new PurchaseCheckOptions());
        var cache = new CandidateAnalysisCache(new MemoryCache(new MemoryCacheOptions()), analyzer, purchaseOptions);

        var services = new ServiceCollection();
        services.AddDbContext<DataContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        var gapOptions = Microsoft.Extensions.Options.Options.Create(new GapAnalysisOptions());
        var catalog = new ReferenceCatalog(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, gapOptions);

        var service = new PurchaseCheckService(
            cache, wardrobeProvider, new SlotResolver(generation), orchestrator, catalog, purchaseOptions, gapOptions, generation);
        return new Fixture(service, analyzer, candidateId, wardrobeProvider);
    }

    private static readonly Guid User = Guid.NewGuid();

    private static PurchaseCheckCommand Command(int? typeOverride = null, params Guid[] exclude) => new()
    {
        UserId = User,
        Photo = Photo,
        AttributeTypeOverride = typeOverride,
        ExcludeItemIds = exclude,
    };

    private static readonly WardrobeItem Tee = Item("tee", Types.TShirt) with { EmbeddingModel = Model };
    private static readonly WardrobeItem Pants = Item("pants", Types.Pants) with { EmbeddingModel = Model };
    private static readonly WardrobeItem Sneakers = Item("sneakers", Types.Sneakers) with { EmbeddingModel = Model };

    [Fact]
    public async Task Check_BetterCandidate_EntersTopAndRanksFirst()
    {
        var f = Create(Analysis(), Tee, Pants, Sneakers);

        var result = await f.Service.CheckAsync(Command(), default);

        Assert.Equal(PurchaseCheckStatus.Ok, result.Status);
        Assert.Equal(OutfitSlot.Top, result.Slot);
        Assert.True(result.Candidate!.IsVirtual);
        Assert.Equal(f.CandidateId, result.CandidateItemId);
        Assert.Equal(1, result.Stats.EnteringTop);
        Assert.Equal([OutfitSlot.Bottom, OutfitSlot.Shoes], result.Stats.PartnerSlots);
        var outfit = Assert.Single(result.Outfits);
        Assert.Equal(1, outfit.Rank);
        Assert.Contains(outfit.Outfit.Items, i => i.Item.Id == f.CandidateId);
    }

    [Fact]
    public async Task Check_WorseCandidate_DoesNotEnterTopAboveExistingOutfits()
    {
        // Кандидат гірший (0.1 проти 0.5): образ з ним є в списку, але стоїть після наявного
        var generation = Wrap(Options());
        var candidateId = CandidateAnalysisCache.IdOf(Photo);
        var wardrobe = new FakeWardrobe(Tee, Pants, Sneakers);
        var orchestrator = new OutfitOfferOrchestrator(
            wardrobe, new FakeWeather(), Filter(),
            new BeamSearchOutfitGenerator(new CandidateBoostScorer(candidateId, boost: 0.1), generation),
            generation, new FixedTime(new DateTime(2026, 7, 15)), NullLogger<OutfitOfferOrchestrator>.Instance);
        var purchaseOptions = Microsoft.Extensions.Options.Options.Create(new PurchaseCheckOptions { TopK = 1 });
        var cache = new CandidateAnalysisCache(new MemoryCache(new MemoryCacheOptions()), new FakeAnalyzer(Analysis()), purchaseOptions);
        var services = new ServiceCollection();
        services.AddDbContext<DataContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        var gapOptions = Microsoft.Extensions.Options.Options.Create(new GapAnalysisOptions());
        var catalog = new ReferenceCatalog(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, gapOptions);
        var service = new PurchaseCheckService(
            cache, wardrobe, new SlotResolver(generation), orchestrator, catalog, purchaseOptions, gapOptions, generation);

        var result = await service.CheckAsync(Command(), default);

        Assert.Equal(PurchaseCheckStatus.Ok, result.Status);
        Assert.Equal(0, result.Stats.EnteringTop);
        Assert.All(result.Outfits, o => Assert.True(o.Rank > 1));
    }

    [Fact]
    public async Task Check_SamePhotoTwice_UsesCachedAnalysisAndKeepsIdsStable()
    {
        var f = Create(Analysis(), Tee, Pants, Sneakers);

        var first = await f.Service.CheckAsync(Command(), default);
        var second = await f.Service.CheckAsync(Command(), default);

        Assert.Equal(1, f.Analyzer.Calls);
        Assert.Equal(first.CandidateItemId, second.CandidateItemId);
        Assert.Equal(
            OutfitKey.Compute(first.Outfits[0].Outfit.Items.Select(i => i.Item.Id)),
            OutfitKey.Compute(second.Outfits[0].Outfit.Items.Select(i => i.Item.Id)));
    }

    [Fact]
    public async Task Check_TypeOverride_ChangesSlotWithoutCallingParseAgain()
    {
        var f = Create(Analysis(Types.Unknown), Tee, Pants, Sneakers);

        var unknown = await f.Service.CheckAsync(Command(), default);
        var fixedByUser = await f.Service.CheckAsync(Command(Types.Shirt), default);

        Assert.Equal(PurchaseCheckStatus.UnknownType, unknown.Status);
        Assert.NotNull(unknown.Candidate);
        Assert.Equal(PurchaseCheckStatus.Ok, fixedByUser.Status);
        Assert.Equal(OutfitSlot.Top, fixedByUser.Slot);
        Assert.Equal(1, f.Analyzer.Calls);
    }

    [Fact]
    public async Task Check_Accessory_IsUnsupportedSlot_WithEmptyFacts()
    {
        var f = Create(Analysis(Types.Hat), Tee, Pants, Sneakers);

        var result = await f.Service.CheckAsync(Command(), default);

        Assert.Equal(PurchaseCheckStatus.UnsupportedSlot, result.Status);
        Assert.Empty(result.Outfits);
        Assert.Equal(0, result.Stats.EnteringTop);
    }

    [Fact]
    public async Task Check_ParseFindsNoClothing_ReturnsNoClothingFound()
    {
        var f = Create(Analysis(success: false), Tee, Pants, Sneakers);

        var result = await f.Service.CheckAsync(Command(), default);

        Assert.Equal(PurchaseCheckStatus.NoClothingFound, result.Status);
        Assert.Null(result.Candidate);
    }

    [Fact]
    public async Task Check_FailedAnalysis_IsNotCached()
    {
        var f = Create(Analysis(success: false), Tee, Pants, Sneakers);

        await f.Service.CheckAsync(Command(), default);
        await f.Service.CheckAsync(Command(), default);

        Assert.Equal(2, f.Analyzer.Calls);
    }

    [Fact]
    public async Task Check_WardrobeWithoutOtherSlots_IsTooSmall()
    {
        var f = Create(Analysis(), Tee, Item("tee2", Types.TShirt));

        var result = await f.Service.CheckAsync(Command(), default);

        Assert.Equal(PurchaseCheckStatus.WardrobeTooSmall, result.Status);
        Assert.Equal(2, result.Stats.SameSlotItems);
        Assert.Empty(result.Outfits);
    }

    [Fact]
    public async Task Check_SimilarItemOfSameSlot_IsReportedAsDuplicate()
    {
        var other = Item("jacket-ish", Types.Coat) with { EmbeddingModel = Model };
        var f = Create(Analysis(), Tee, other, Pants, Sneakers);

        var result = await f.Service.CheckAsync(Command(), default);

        // Tee: той самий слот і той самий ембединг (косинус 1); пальто іншого слота не рахується
        var duplicate = Assert.Single(result.Duplicates);
        Assert.Equal(Tee.Id, duplicate.Item.Id);
        Assert.InRange(duplicate.Similarity, 0.999, 1.001);
    }

    [Fact]
    public async Task Check_ExcludedItem_IsNotReportedAsDuplicate()
    {
        var f = Create(Analysis(), Tee, Pants, Sneakers);

        var result = await f.Service.CheckAsync(Command(null, Tee.Id), default);

        Assert.Empty(result.Duplicates);
        Assert.Equal(0, result.Stats.SameSlotItems);
    }

    [Fact]
    public async Task Check_EmbeddingModelMismatch_DoesNotCompareAndWarns()
    {
        var foreign = Tee with { EmbeddingModel = "other-model" };
        var f = Create(Analysis(), foreign, Pants, Sneakers);

        var result = await f.Service.CheckAsync(Command(), default);

        Assert.Empty(result.Duplicates);
        Assert.Contains(result.Warnings, w => w.Contains("different embedding model"));
    }

    [Fact]
    public async Task Check_CandidateFillsMissingSlot_DoesNotWarnAboutBaselineGap()
    {
        // Без кандидата образів немає (немає низу), з ним є: попередження baseline-прогону було б оманливим
        var f = Create(Analysis(Types.Pants), Tee, Sneakers);

        var result = await f.Service.CheckAsync(Command(), default);

        Assert.Equal(PurchaseCheckStatus.Ok, result.Status);
        Assert.NotEmpty(result.Outfits);
        Assert.DoesNotContain(result.Warnings, w => w.StartsWith("No outfit could be composed"));
    }

    [Fact]
    public async Task Check_LoadsTheWardrobeOnce_ForBothGenerations()
    {
        var f = Create(Analysis(), Tee, Pants, Sneakers);

        await f.Service.CheckAsync(Command(), default);

        Assert.Equal(1, f.Wardrobe.Calls);
    }

    [Fact]
    public async Task Check_DoesNotLeakCoordinatesWarning()
    {
        var f = Create(Analysis(), Tee, Pants, Sneakers);

        var result = await f.Service.CheckAsync(Command(), default);

        Assert.DoesNotContain(result.Warnings, w => w.StartsWith("No coordinates provided"));
    }
}
