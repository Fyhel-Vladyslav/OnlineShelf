using Microsoft.Extensions.Options;
using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Host.Services;
using PersonalizationService.src.PersonalizationService.Host.Services.Reports;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;

namespace PersonalizationService.Tests;

public class ReportMathTests
{
    [Fact]
    public void Pearson_is_plus_or_minus_one_for_linear_relations()
    {
        double[] x = [1, 2, 3, 4];

        Assert.Equal(1.0, ReportMath.Pearson(x, [2, 4, 6, 8])!.Value, 12);
        Assert.Equal(-1.0, ReportMath.Pearson(x, [8, 6, 4, 2])!.Value, 12);
    }

    [Fact]
    public void Correlation_is_not_defined_without_spread_or_enough_points()
    {
        Assert.Null(ReportMath.Pearson([1, 2, 3], [5, 5, 5]));
        Assert.Null(ReportMath.Pearson([1, 2], [1, 2]));
        Assert.Null(ReportMath.Pearson([1, 2, 3], [1, 2]));
    }

    [Fact]
    public void Spearman_sees_monotone_but_nonlinear_relation_as_perfect()
    {
        Assert.Equal(1.0, ReportMath.Spearman([1, 2, 3, 4, 5], [1, 4, 9, 16, 100])!.Value, 12);
        Assert.True(ReportMath.Pearson([1, 2, 3, 4, 5], [1, 4, 9, 16, 100])!.Value < 1.0);
    }

    [Fact]
    public void Ranks_give_ties_the_average_rank()
    {
        Assert.Equal([1.0, 2.5, 2.5, 4.0], ReportMath.Ranks([10, 20, 20, 30]));
    }
}

public class ReplayEvaluatorTests
{
    private static readonly Guid User = Guid.NewGuid();

    /// <summary>
    /// Три образи: позиція 1 blue (модель 0.9), позиція 2 green (0.8), позиція 3 red (0.5). Користувач щоразу вибирає red.
    /// Річ в кожного образу нова, тож персоналізація може триматися лише на кольорі.
    /// </summary>
    private static ReplayEvent Event(Guid user, DateTime at)
    {
        ShownOutfit Make(int position, string color, double model) =>
            TestData.Outfit(position, TestData.Item("Top", color), TestData.Item("Bottom", color)) with { ModelScore = model, FinalScore = model };

        var outfits = new[] { Make(1, "blue", 0.9), Make(2, "green", 0.8), Make(3, "red", 0.5) };
        return new ReplayEvent(user, at, outfits[2].OutfitKey, outfits);
    }

    private static List<ReplayEvent> Series(Guid user, int count) =>
        Enumerable.Range(0, count).Select(i => Event(user, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc).AddHours(i))).ToList();

    [Fact]
    public void Learning_a_consistent_preference_beats_the_model_order()
    {
        var result = ReplayEvaluator.Evaluate(Series(User, 12), new PersonalizationOptions());

        Assert.Equal(11, result.Evaluated);                       // перша подія не має історії
        Assert.Equal(0.0, result.BaselineTop1);                   // модель ставить red на третє місце
        Assert.True(result.PersonalizedTop1 > 0);
        Assert.True(result.PersonalizedMrr > result.BaselineMrr);
        Assert.Equal(1.0 / 3, result.BaselineMrr, 12);
    }

    [Fact]
    public void Zero_gamma_turns_personalization_off_and_equals_the_baseline()
    {
        var result = ReplayEvaluator.Evaluate(Series(User, 12), new PersonalizationOptions { Gamma = 0 });

        Assert.Equal(result.BaselineMrr, result.PersonalizedMrr, 12);
        Assert.Equal(result.BaselineTop1, result.PersonalizedTop1, 12);
    }

    [Fact]
    public void Profiles_of_different_users_do_not_leak_into_each_other()
    {
        // Другий користувач має лише одну подію: історії ще немає, оцінювати нічого
        var events = Series(User, 5).Concat([Event(Guid.NewGuid(), new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc))]).ToList();

        var result = ReplayEvaluator.Evaluate(events, new PersonalizationOptions());

        Assert.Equal(4, result.Evaluated);
    }

    [Fact]
    public void Events_are_replayed_in_time_order_regardless_of_input_order()
    {
        var series = Series(User, 10);
        var shuffled = series.OrderByDescending(e => e.At).ToList();

        var a = ReplayEvaluator.Evaluate(series, new PersonalizationOptions());
        var b = ReplayEvaluator.Evaluate(shuffled, new PersonalizationOptions());

        Assert.Equal(a, b);
    }

    [Fact]
    public void Base_score_falls_back_to_final_score_without_the_multiplier()
    {
        var outfit = TestData.Outfit(1, TestData.Item("Top"), TestData.Item("Bottom")) with { FinalScore = 0.6, PersonalMultiplier = 1.2 };

        Assert.Equal(0.5, ReplayEvaluator.BaseScore(outfit), 12);
        Assert.Equal(0.9, ReplayEvaluator.BaseScore(outfit with { ModelScore = 0.9 }));
    }
}

public class ReportServiceTests
{
    private readonly TestClock _clock = new();
    private readonly DataContext _db = TestData.NewDb();
    private readonly IOptions<PersonalizationOptions> _options = Options.Create(new PersonalizationOptions());

    public ReportServiceTests()
    {
        DatabaseSeeder.SeedAsync(_db).GetAwaiter().GetResult();
    }

    /// <summary>Користувач натискає «Спробую» на образі з заданим скором моделі й множником, а через два дні оцінює його.</summary>
    private async Task RatedTryAsync(double modelScore, double multiplier, int rating, string version = "v1", params string[] tags)
    {
        var user = Guid.NewGuid();
        var outfit = TestData.Outfit(2, TestData.Item("Top"), TestData.Item("Bottom")) with { ModelScore = modelScore, PersonalMultiplier = multiplier };
        var other = TestData.Outfit(1, TestData.Item("Top"), TestData.Item("Bottom"));
        await new TryEventService(_db, _clock).RecordAsync(new RecordTryRequest
        {
            UserId = user, GenerationId = Guid.NewGuid(), ScorerVersion = version,
            ChosenOutfitKey = outfit.OutfitKey, Outfits = [other, outfit],
        }, default);

        _clock.Advance(TimeSpan.FromDays(2));
        var prompts = new PromptService(_db, _clock, _options);
        var prompt = (await prompts.GetPromptAsync(user, default))!;
        await prompts.MarkShownAsync(prompt.PromptId, user, default);
        var result = await prompts.AnswerAsync(prompt.PromptId, user, rating, tags, default);
        Assert.Equal(PromptOutcome.Ok, result.Outcome);
    }

    private ReportService Reports => new(_db, _clock, _options);

    [Fact]
    public async Task Empty_database_gives_an_empty_report()
    {
        var report = await Reports.GetSummaryAsync(30, default);

        Assert.Equal(0, report.Tries.Total);
        Assert.Null(report.Tries.MeanChosenPosition);
        Assert.Null(report.Prompts.AnswerRate);
        Assert.Equal(0, report.Ratings.Count);
        Assert.Empty(report.Tags);
        Assert.Null(report.ModelCorrelation.Overall.Pearson);
    }

    [Fact]
    public async Task Ratings_that_follow_the_model_score_give_a_positive_correlation_and_rising_terciles()
    {
        (double Model, int Rating)[] data = [(0.2, 1), (0.4, 2), (0.5, 3), (0.6, 4), (0.8, 5), (0.9, 5)];
        foreach (var (model, rating) in data)
        {
            await RatedTryAsync(model, 1.0, rating);
        }

        var report = await Reports.GetSummaryAsync(30, default);

        var overall = report.ModelCorrelation.Overall;
        Assert.Equal(6, overall.Count);
        Assert.True(overall.Pearson > 0.9);
        Assert.True(overall.Spearman > 0.9);
        Assert.Equal(3, overall.Terciles.Count);
        Assert.True(overall.Terciles[0].MeanRating < overall.Terciles[1].MeanRating);
        Assert.True(overall.Terciles[1].MeanRating < overall.Terciles[2].MeanRating);
        Assert.Equal(0, report.ModelCorrelation.WithoutModelScore);
    }

    [Fact]
    public async Task Correlation_is_split_by_scorer_version()
    {
        foreach (var (model, rating) in new[] { (0.2, 1), (0.5, 3), (0.9, 5) })
        {
            await RatedTryAsync(model, 1.0, rating, "v1");
            await RatedTryAsync(model, 1.0, 6 - rating, "v2");
        }

        var report = await Reports.GetSummaryAsync(30, default);

        Assert.Equal(["v1", "v2"], report.ModelCorrelation.ByScorerVersion.Select(r => r.ScorerVersion));
        Assert.True(report.ModelCorrelation.ByScorerVersion[0].Pearson > 0.9);
        Assert.True(report.ModelCorrelation.ByScorerVersion[1].Pearson < -0.9);
    }

    [Fact]
    public async Task Tags_are_counted_by_code_and_category_among_low_ratings()
    {
        await RatedTryAsync(0.5, 1.0, 1, "v1", "colors_clash", "style_mismatch");
        await RatedTryAsync(0.5, 1.0, 2, "v1", "colors_clash");
        await RatedTryAsync(0.5, 1.0, 3, "v1", "wrong_weather");
        await RatedTryAsync(0.5, 1.0, 5);

        var report = await Reports.GetSummaryAsync(30, default);

        var clash = report.Tags.Single(t => t.Code == "colors_clash");
        Assert.Equal(2, clash.Count);
        Assert.Equal("Scorer", clash.Category);
        Assert.Equal(2.0 / 3, clash.ShareOfLowRatings, 12);   // три відповіді з оцінкою ≤ 3
        Assert.Equal(1.5, clash.MeanRating, 12);
        Assert.Equal("colors_clash", report.Tags[0].Code);

        // Дві категорії в одній відповіді (colors_clash + style_mismatch це обидві Scorer) рахуються один раз
        var scorer = report.Categories.Single(c => c.Category == "Scorer");
        Assert.Equal(2, scorer.Responses);
        Assert.Equal(1, report.Categories.Single(c => c.Category == "Filter").Responses);
    }

    [Fact]
    public async Task Prompt_and_rating_statistics_are_reported()
    {
        await RatedTryAsync(0.5, 1.0, 4);
        await RatedTryAsync(0.5, 1.0, 5);

        var report = await Reports.GetSummaryAsync(30, default);

        Assert.Equal(2, report.Tries.Total);
        Assert.Equal(2, report.Tries.Users);
        Assert.Equal(2, report.Tries.ChosenPositions.Single().Position);
        Assert.Equal(1.0, report.Tries.ChosenPositions.Single().Share);
        Assert.Equal(2, report.Prompts.Answered);
        Assert.Equal(1.0, report.Prompts.AnswerRate);
        Assert.Equal(4.5, report.Ratings.Mean);
        Assert.Equal([0, 0, 0, 1, 1], report.Ratings.Distribution);
    }

    [Fact]
    public async Task Personalization_effect_groups_ratings_by_the_multiplier_that_was_applied()
    {
        await RatedTryAsync(0.5, 1.2, 5);
        await RatedTryAsync(0.5, 1.2, 4);
        await RatedTryAsync(0.5, 1.0, 3);
        await RatedTryAsync(0.5, 0.8, 2);

        var report = await Reports.GetSummaryAsync(30, default);

        Assert.Equal(1, report.PersonalizationEffect[0].Count);
        Assert.Equal(2.0, report.PersonalizationEffect[0].MeanRating);
        Assert.Equal(3.0, report.PersonalizationEffect[1].MeanRating);
        Assert.Equal(2, report.PersonalizationEffect[2].Count);
        Assert.Equal(4.5, report.PersonalizationEffect[2].MeanRating);
    }

    [Fact]
    public async Task Period_limits_what_is_reported()
    {
        await RatedTryAsync(0.5, 1.0, 5);
        _clock.Advance(TimeSpan.FromDays(40));

        var recent = await Reports.GetSummaryAsync(30, default);
        var wide = await Reports.GetSummaryAsync(90, default);

        Assert.Equal(0, recent.Tries.Total);
        Assert.Equal(1, wide.Tries.Total);
    }

    [Fact]
    public async Task Replay_returns_one_row_per_parameter_combination_best_first()
    {
        var user = Guid.NewGuid();
        for (var i = 0; i < 8; i++)
        {
            ShownOutfit Make(int position, string color, double model) =>
                TestData.Outfit(position, TestData.Item("Top", color), TestData.Item("Bottom", color)) with { ModelScore = model };
            var outfits = new[] { Make(1, "blue", 0.9), Make(2, "green", 0.8), Make(3, "red", 0.5) };
            await new TryEventService(_db, _clock).RecordAsync(new RecordTryRequest
            {
                UserId = user, GenerationId = Guid.NewGuid(), ScorerVersion = "v1",
                ChosenOutfitKey = outfits[2].OutfitKey, Outfits = [.. outfits],
            }, default);
            _clock.Advance(TimeSpan.FromHours(1));
        }

        var results = await Reports.ReplayAsync(30, [0, 0.5, 1.0], [3], [60], default);

        Assert.Equal(3, results.Count);
        Assert.Equal(0, results[^1].Gamma);                                       // γ = 0 це базова лінія й найгірше тут
        Assert.True(results[0].PersonalizedMrr > results[^1].PersonalizedMrr);
        Assert.All(results, r => Assert.Equal(7, r.Evaluated));
    }
}
