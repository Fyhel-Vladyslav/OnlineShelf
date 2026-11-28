using Microsoft.Extensions.Logging.Abstractions;
using OutfitOfferService.src.OutfitOfferService.Common.Interfaces;
using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Host.Features.Services;
using OutfitOfferService.src.OutfitOfferService.Host.Services.OutfitGeneration;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Personalization;
using static OutfitOfferService.Tests.TestData;

namespace OutfitOfferService.Tests;

public class PersonalMultiplierTests
{
    private static readonly PersonalizationOptions Defaults = new();
    private static readonly SlotResolver Slots = new(Wrap(Options()));

    private static PersonalProfile Profile(params (string Key, double Multiplier)[] entries) =>
        new(entries.ToDictionary(e => e.Key, e => e.Multiplier), 5);

    private static double Compute(PersonalProfile profile, PersonalizationOptions? options = null, params WardrobeItem[] items) =>
        PersonalMultiplier.Compute(items, profile, i => Slots.Resolve(i.AttributeType), options ?? Defaults);

    private static WardrobeItem Colored(string name, int type, string color, string second = "") =>
        Item(name, type) with { ColorMain = color, ColorSecond = second };

    [Fact]
    public void Neutral_profile_gives_exactly_one()
    {
        Assert.Equal(1.0, Compute(PersonalProfile.Neutral, null, Colored("tee", Types.TShirt, "red"), Item("pants", Types.Pants)));
    }

    [Fact]
    public void Single_known_color_multiplies_the_outfit_by_its_multiplier()
    {
        var multiplier = Compute(Profile(("color:red", 1.2)), null, Colored("tee", Types.TShirt, "red"), Item("pants", Types.Pants));

        Assert.Equal(1.2, multiplier, 12);
    }

    [Fact]
    public void Features_without_a_record_are_neutral_and_dilute_the_mean()
    {
        // Кольори {red, blue}: red 1.2, blue без запису → mean ln = ln(1.2) / 2
        var multiplier = Compute(
            Profile(("color:red", 1.2)), null, Colored("tee", Types.TShirt, "red"), Colored("pants", Types.Pants, "blue"));

        Assert.Equal(Math.Sqrt(1.2), multiplier, 12);
    }

    [Fact]
    public void Repeated_color_counts_once_like_in_the_profile_builder()
    {
        var multiplier = Compute(
            Profile(("color:red", 1.2)), null, Colored("tee", Types.TShirt, "red"), Colored("pants", Types.Pants, "RED"));

        Assert.Equal(1.2, multiplier, 12);
    }

    [Fact]
    public void Second_color_is_used_and_an_empty_one_is_ignored()
    {
        var both = Compute(Profile(("color:white", 1.2)), null, Colored("tee", Types.TShirt, "red", " White "));
        var empty = Compute(Profile(("color:", 1.2)), null, Colored("tee", Types.TShirt, "red"));

        Assert.Equal(Math.Sqrt(1.2), both, 12);   // {red, white}
        Assert.Equal(1.0, empty);
    }

    [Fact]
    public void Item_key_is_used_for_real_items_and_ignored_for_virtual_ones()
    {
        var real = Item("tee", Types.TShirt);
        var virtualItem = Item("virtual", Types.Pants) with { IsVirtual = true };

        var multiplier = Compute(Profile(($"item:{real.Id:D}", 1.2), ($"item:{virtualItem.Id:D}", 1.3)), null, real, virtualItem);

        // Група item має лише одну ознаку (реальну річ): віртуальна не дає ключа й не розбавляє середнє
        Assert.Equal(1.2, multiplier, 12);
    }

    [Fact]
    public void Slot_and_pattern_groups_contribute_with_their_weights()
    {
        var items = new[] { Item("tee", Types.TShirt) with { AttributePattern = 3 }, Item("pants", Types.Pants) with { AttributePattern = 3 } };
        var profile = Profile(("pattern:3", 1.2), ("slot:Top", 1.1));

        var defaultWeights = Compute(profile, null, items);
        var noPattern = Compute(profile, new PersonalizationOptions { GroupWeights = new GroupWeightsOptions { Pattern = 0 } }, items);

        Assert.Equal(1.2 * Math.Sqrt(1.1), defaultWeights, 12);   // pattern 1.2 · mean(slot Top 1.1, slot Bottom –)
        Assert.Equal(Math.Sqrt(1.1), noPattern, 12);
    }

    [Fact]
    public void Result_is_clamped_to_the_configured_range()
    {
        var items = new[] { Colored("tee", Types.TShirt, "red") with { AttributePattern = 1 } };
        var high = Profile(("color:red", 1.3), ("pattern:1", 1.3), ("slot:Top", 1.3));
        var low = Profile(("color:red", 0.7), ("pattern:1", 0.7), ("slot:Top", 0.7));

        Assert.Equal(Defaults.MaxMultiplier, Compute(high, null, items));
        Assert.Equal(Defaults.MinMultiplier, Compute(low, null, items));
    }
}

public class PersonalizedOutfitScorerTests
{
    private static readonly SlotResolver Slots = new(Wrap(Options()));

    private static readonly WardrobeItem RedTee = Item("red tee", Types.TShirt) with { ColorMain = "red" };
    private static readonly WardrobeItem BlueTee = Item("blue tee", Types.TShirt) with { ColorMain = "blue" };
    private static readonly WardrobeItem Pants = Item("pants", Types.Pants);
    private static readonly WardrobeItem Sneakers = Item("sneakers", Types.Sneakers);

    private static PersonalizedOutfitScorer Scorer(IOutfitScorer inner, IPersonalizationContext context) =>
        new(inner, context, Slots, Wrap2(new PersonalizationOptions()));

    private static Microsoft.Extensions.Options.IOptions<PersonalizationOptions> Wrap2(PersonalizationOptions o) =>
        Microsoft.Extensions.Options.Options.Create(o);

    private static IReadOnlyList<IReadOnlyList<WardrobeItem>> Outfits(params WardrobeItem[][] outfits) =>
        outfits.Select(o => (IReadOnlyList<WardrobeItem>)o).ToList();

    [Fact]
    public async Task Without_a_leased_profile_scores_pass_through_untouched()
    {
        var inner = new FakeScorer();
        var scorer = Scorer(inner, new PersonalizationContext());

        var plain = (await inner.ScoreAsync(Outfits([RedTee, Pants])))[0];
        var scored = (await scorer.ScoreAsync(Outfits([RedTee, Pants])))[0];

        Assert.Equal(plain.FinalScore, scored.FinalScore);
        Assert.Equal(1.0, scored.PersonalMultiplier);
        Assert.Null(scored.ModelScore);
    }

    [Fact]
    public async Task Neutral_profile_passes_through_too()
    {
        var context = new PersonalizationContext();
        using var lease = context.Lease(PersonalProfile.Neutral);

        var scored = (await Scorer(new FakeScorer(), context).ScoreAsync(Outfits([RedTee, Pants])))[0];

        Assert.Equal(1.0, scored.PersonalMultiplier);
        Assert.Equal(scored.FinalScore, scored.RawModelScore);
    }

    [Fact]
    public async Task Leased_profile_multiplies_final_score_and_keeps_the_raw_model_score()
    {
        var inner = new FakeScorer();
        var context = new PersonalizationContext();
        var profile = new PersonalProfile(new Dictionary<string, double> { ["color:red"] = 1.2 }, 3);

        var model = (await inner.ScoreAsync(Outfits([RedTee, Pants])))[0];
        using var lease = context.Lease(profile);
        var scored = (await Scorer(inner, context).ScoreAsync(Outfits([RedTee, Pants])))[0];

        Assert.Equal(1.2, scored.PersonalMultiplier, 12);
        Assert.Equal(model.FinalScore * 1.2, scored.FinalScore, 12);
        Assert.Equal(model.FinalScore, scored.ModelScore);
        Assert.Equal(model.GraphLevelScore, scored.GraphLevelScore);
    }

    [Fact]
    public async Task Results_keep_the_order_of_the_input_outfits()
    {
        var context = new PersonalizationContext();
        using var lease = context.Lease(new PersonalProfile(new Dictionary<string, double> { ["color:red"] = 1.2 }, 3));

        var scored = await Scorer(new FakeScorer(), context).ScoreAsync(Outfits([BlueTee, Pants], [RedTee, Pants]));

        Assert.Equal(1.0, scored[0].PersonalMultiplier);
        Assert.Equal(1.2, scored[1].PersonalMultiplier, 12);
    }

    [Fact]
    public void Releasing_the_lease_clears_the_context()
    {
        var context = new PersonalizationContext();
        var lease = context.Lease(new PersonalProfile(new Dictionary<string, double> { ["color:red"] = 1.2 }, 1));
        Assert.NotNull(context.Profile);

        lease.Dispose();

        Assert.Null(context.Profile);
    }

    [Fact]
    public async Task Beam_search_ranks_by_the_personalized_score()
    {
        var model = new FakeScorer().Likes(BlueTee, Pants, 0.9);
        var context = new PersonalizationContext();
        var options = Wrap(Options());
        var generator = new BeamSearchOutfitGenerator(Scorer(model, context), options);
        var pool = Filter().Apply([RedTee, BlueTee, Pants, Sneakers], Context());

        var plain = await generator.GenerateAsync(pool, 2);
        PersonalProfile profile = new(new Dictionary<string, double> { ["color:red"] = 1.3, ["color:blue"] = 0.7 }, 4);
        OutfitGenerationResult personalized;
        using (context.Lease(profile))
        {
            personalized = await generator.GenerateAsync(pool, 2);
        }

        Assert.Contains(BlueTee, plain.Outfits[0].Items.Select(i => i.Item));
        Assert.Contains(RedTee, personalized.Outfits[0].Items.Select(i => i.Item));
        Assert.Equal(1.3, personalized.Outfits[0].Score.PersonalMultiplier, 12);
        Assert.Equal(0.7, personalized.Outfits[1].Score.PersonalMultiplier, 12);
    }
}

public class OrchestratorPersonalizationTests
{
    private sealed class FakeWardrobe(params WardrobeItem[] items) : IWardrobeProvider
    {
        public Task<IReadOnlyList<WardrobeItem>> GetWardrobeAsync(Guid userId, bool onlyFavorite, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<WardrobeItem>>(items);
    }

    private sealed class NoWeather : IWeatherService
    {
        public Task<WeatherSnapshot> GetCurrentWeatherAsync(double lat, double lon, CancellationToken ct = default) =>
            throw new HttpRequestException("not used");
    }

    private sealed class FakeProfiles(Func<Guid, CancellationToken, Task<PersonalProfile>> get) : IPersonalizationProfileProvider
    {
        public int Calls { get; private set; }

        public Task<PersonalProfile> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            Calls++;
            return get(userId, cancellationToken);
        }
    }

    private static readonly WardrobeItem RedTee = Item("red tee", Types.TShirt) with { ColorMain = "red" };
    private static readonly WardrobeItem BlueTee = Item("blue tee", Types.TShirt) with { ColorMain = "blue" };
    private static readonly WardrobeItem Pants = Item("pants", Types.Pants);
    private static readonly WardrobeItem Sneakers = Item("sneakers", Types.Sneakers);

    private static (OutfitOfferOrchestrator Orchestrator, PersonalizationContext Context) Create(
        FakeProfiles? profiles, PersonalizationOptions? options = null)
    {
        var generation = Wrap(Options());
        var personalization = Microsoft.Extensions.Options.Options.Create(options ?? new PersonalizationOptions());
        var context = new PersonalizationContext();
        var scorer = new PersonalizedOutfitScorer(
            new FakeScorer().Likes(BlueTee, Pants, 0.9), context, new SlotResolver(generation), personalization);

        var orchestrator = new OutfitOfferOrchestrator(
            new FakeWardrobe(RedTee, BlueTee, Pants, Sneakers),
            new NoWeather(),
            Filter(),
            new BeamSearchOutfitGenerator(scorer, generation),
            generation,
            TimeProvider.System,
            NullLogger<OutfitOfferOrchestrator>.Instance,
            profiles,
            context,
            personalization);
        return (orchestrator, context);
    }

    private static readonly PersonalProfile PrefersRed =
        new(new Dictionary<string, double> { ["color:red"] = 1.3, ["color:blue"] = 0.7 }, 6);

    [Fact]
    public async Task Profile_changes_the_ranking_and_is_released_after_generation()
    {
        var (orchestrator, context) = Create(new FakeProfiles((_, _) => Task.FromResult(PrefersRed)));

        var result = await orchestrator.GenerateAsync(new GenerateOfferCommand { UserId = Guid.NewGuid(), TopN = 2 });

        Assert.True(result.IsSuccess);
        Assert.Contains(RedTee, result.Outfits[0].Items.Select(i => i.Item));
        Assert.Equal(1.3, result.Outfits[0].Score.PersonalMultiplier, 12);
        Assert.DoesNotContain(result.Warnings, w => w.Contains("Personalization"));
        Assert.Null(context.Profile);
    }

    [Fact]
    public async Task Unavailable_profile_falls_back_to_neutral_multipliers_with_a_warning()
    {
        var (orchestrator, _) = Create(new FakeProfiles((_, _) => throw new Grpc.Core.RpcException(
            new Grpc.Core.Status(Grpc.Core.StatusCode.DeadlineExceeded, "deadline"))));

        var result = await orchestrator.GenerateAsync(new GenerateOfferCommand { UserId = Guid.NewGuid(), TopN = 2 });

        Assert.True(result.IsSuccess);
        Assert.NotEmpty(result.Outfits);
        Assert.Contains(BlueTee, result.Outfits[0].Items.Select(i => i.Item));   // порядок за моделлю
        Assert.All(result.Outfits, o => Assert.Equal(1.0, o.Score.PersonalMultiplier));
        Assert.Contains(result.Warnings, w => w.Contains("Personalization is unavailable"));
    }

    [Fact]
    public async Task Any_provider_failure_is_a_fallback_not_an_error()
    {
        var (orchestrator, _) = Create(new FakeProfiles((_, _) => throw new InvalidOperationException("bad channel")));

        var result = await orchestrator.GenerateAsync(new GenerateOfferCommand { UserId = Guid.NewGuid() });

        Assert.True(result.IsSuccess);
        Assert.Contains(result.Warnings, w => w.Contains("Personalization is unavailable"));
    }

    [Fact]
    public async Task Cancellation_by_the_caller_is_not_swallowed_as_a_fallback()
    {
        using var cts = new CancellationTokenSource();
        var (orchestrator, _) = Create(new FakeProfiles((_, ct) =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(PersonalProfile.Neutral);
        }));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => orchestrator.GenerateAsync(new GenerateOfferCommand { UserId = Guid.NewGuid() }, cts.Token));
    }

    [Fact]
    public async Task Disabled_personalization_does_not_ask_for_a_profile()
    {
        var profiles = new FakeProfiles((_, _) => Task.FromResult(PrefersRed));
        var (orchestrator, _) = Create(profiles, new PersonalizationOptions { Enabled = false });

        var result = await orchestrator.GenerateAsync(new GenerateOfferCommand { UserId = Guid.NewGuid(), TopN = 2 });

        Assert.Equal(0, profiles.Calls);
        Assert.All(result.Outfits, o => Assert.Equal(1.0, o.Score.PersonalMultiplier));
        Assert.Empty(result.Warnings.Where(w => w.Contains("Personalization")));
    }

    [Fact]
    public async Task Without_a_provider_generation_works_as_before()
    {
        var (orchestrator, _) = Create(profiles: null);

        var result = await orchestrator.GenerateAsync(new GenerateOfferCommand { UserId = Guid.NewGuid() });

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Warnings.Where(w => w.Contains("Personalization")));
    }

    [Fact]
    public async Task Profile_is_requested_for_the_requesting_user()
    {
        var userId = Guid.NewGuid();
        Guid? asked = null;
        var (orchestrator, _) = Create(new FakeProfiles((id, _) =>
        {
            asked = id;
            return Task.FromResult(PersonalProfile.Neutral);
        }));

        await orchestrator.GenerateAsync(new GenerateOfferCommand { UserId = userId });

        Assert.Equal(userId, asked);
    }
}
