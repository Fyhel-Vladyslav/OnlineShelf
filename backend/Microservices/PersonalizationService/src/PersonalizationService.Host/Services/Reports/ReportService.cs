using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;
using PersonalizationService.src.PersonalizationService.Repository.EfCore.Entities;

namespace PersonalizationService.src.PersonalizationService.Host.Services.Reports;

public sealed record PositionStat(int Position, int Count, double Share);

public sealed record TriesReport(
    int Total, int Users, IReadOnlyDictionary<string, int> ByScorerVersion,
    IReadOnlyList<PositionStat> ChosenPositions, double? MeanChosenPosition);

public sealed record PromptsReport(IReadOnlyDictionary<string, int> ByStatus, int Asked, int Answered, double? AnswerRate);

public sealed record RatingsReport(int Count, double? Mean, IReadOnlyList<int> Distribution);

/// <summary>Тег відгуку: скільки разів обрано, частка серед відповідей з низькою оцінкою (1–3) і середня оцінка з ним.</summary>
public sealed record TagStat(string Code, string Category, int Count, double ShareOfLowRatings, double MeanRating);

/// <summary>Категорія тегів показує, куди дивитися: Scorer (модель), Filter (фільтри), DataQuality (дані), Diversity, Personal, Other.</summary>
public sealed record CategoryStat(string Category, int Responses, double ShareOfLowRatings);

public sealed record TercileStat(string Label, int Count, double? MeanRating);

public sealed record CorrelationRow(
    string ScorerVersion, int Count, double? Pearson, double? Spearman, double? MeanModelScore, IReadOnlyList<TercileStat> Terciles);

public sealed record ModelCorrelationReport(
    CorrelationRow Overall, IReadOnlyList<CorrelationRow> ByScorerVersion, int WithoutModelScore);

public sealed record EffectBucket(string Label, int Count, double? MeanRating);

public sealed record SummaryReport(
    DateTime From,
    DateTime To,
    TriesReport Tries,
    PromptsReport Prompts,
    RatingsReport Ratings,
    IReadOnlyList<TagStat> Tags,
    IReadOnlyList<CategoryStat> Categories,
    ModelCorrelationReport ModelCorrelation,
    IReadOnlyList<EffectBucket> PersonalizationEffect);

/// <summary>
/// Моніторинг (PLAN_05, фаза 5): чи корелює скор моделі з оцінками, куди вказують теги, чи не вирішує все позиція показу
/// і чи покращують персональні множники оцінки. Усе рахується в пам'яті з події/відповіді за період, тож звіт обмежений
/// MaxResponses/MaxEvents найновіших записів (на великих обсягах це місце для окремої агрегації в БД).
/// </summary>
public sealed class ReportService(DataContext db, TimeProvider timeProvider, IOptions<PersonalizationOptions> options)
{
    public const int MaxResponses = 5000;
    public const int MaxReplayEvents = 5000;
    public const int MaxReplayCombinations = 50;

    /// <summary>Межі, в яких множник образу вважається «нейтральним» у звіті про ефект персоналізації.</summary>
    public const double NeutralBand = 0.02;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task<SummaryReport> GetSummaryAsync(int days, CancellationToken ct)
    {
        var to = Now;
        var from = to - TimeSpan.FromDays(days);

        var tries = await db.TryEvents.AsNoTracking()
            .Where(e => e.CreatedAt >= from)
            .Select(e => new { e.UserId, e.ScorerVersion, e.ChosenPosition })
            .ToListAsync(ct);

        var prompts = await db.FeedbackPrompts.AsNoTracking()
            .Where(p => p.CreatedAt >= from)
            .Select(p => new { p.Status, p.AskedCount })
            .ToListAsync(ct);

        var answered = await db.FeedbackResponses.AsNoTracking()
            .Where(r => r.AnsweredAt >= from)
            .Join(db.FeedbackPrompts.AsNoTracking(), r => r.PromptId, p => p.Id, (r, p) => new { r.Id, r.Rating, p.TryEventId, p.OutfitKey })
            .Join(db.TryEvents.AsNoTracking(), x => x.TryEventId, e => e.Id,
                (x, e) => new { x.Id, x.Rating, x.OutfitKey, e.ScorerVersion, e.Shown })
            .OrderByDescending(x => x.Id)
            .Take(MaxResponses)
            .ToListAsync(ct);

        var responseIds = answered.Select(a => a.Id).ToList();
        var tagLinks = await db.FeedbackResponseTags.AsNoTracking()
            .Where(t => responseIds.Contains(t.ResponseId))
            .Select(t => new { t.ResponseId, t.TagCode })
            .ToListAsync(ct);
        var tagCategories = await db.FeedbackTags.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Category, ct);

        var rated = answered.Select(a =>
        {
            var chosen = (JsonSerializer.Deserialize<List<ShownOutfit>>(a.Shown, Json) ?? []).FirstOrDefault(o => o.OutfitKey == a.OutfitKey);
            return new RatedOutfit(a.Id, a.Rating, a.ScorerVersion, chosen?.ModelScore, chosen?.PersonalMultiplier ?? 1.0);
        }).ToList();

        return new SummaryReport(
            from, to,
            BuildTries(tries.Select(t => (t.UserId, t.ScorerVersion, t.ChosenPosition)).ToList()),
            BuildPrompts(prompts.Select(p => (p.Status, p.AskedCount)).ToList()),
            BuildRatings(rated),
            BuildTags(rated, tagLinks.Select(t => (t.ResponseId, t.TagCode)).ToList(), tagCategories),
            BuildCategories(rated, tagLinks.Select(t => (t.ResponseId, t.TagCode)).ToList(), tagCategories),
            BuildCorrelation(rated),
            BuildEffect(rated));
    }

    public async Task<IReadOnlyList<ReplayResult>> ReplayAsync(
        int days, IReadOnlyList<double> gammas, IReadOnlyList<double> priorKs, IReadOnlyList<double> halfLives, CancellationToken ct)
    {
        var from = Now - TimeSpan.FromDays(days);

        var rows = await db.TryEvents.AsNoTracking()
            .Where(e => e.CreatedAt >= from)
            .OrderByDescending(e => e.CreatedAt)
            .Take(MaxReplayEvents)
            .Select(e => new { e.UserId, e.CreatedAt, e.ChosenOutfitKey, e.Shown })
            .ToListAsync(ct);

        var events = rows
            .Select(r => new ReplayEvent(r.UserId, r.CreatedAt, r.ChosenOutfitKey, JsonSerializer.Deserialize<List<ShownOutfit>>(r.Shown, Json) ?? []))
            .ToList();

        var defaults = options.Value;
        var results = new List<ReplayResult>();
        foreach (var gamma in gammas)
        foreach (var priorK in priorKs)
        foreach (var halfLife in halfLives)
        {
            var settings = new PersonalizationOptions
            {
                PositionWeights = defaults.PositionWeights,
                PositionWeightTail = defaults.PositionWeightTail,
                RatingPriorK = defaults.RatingPriorK,
                RatingWeight = defaults.RatingWeight,
                MinMultiplier = defaults.MinMultiplier,
                MaxMultiplier = defaults.MaxMultiplier,
                Gamma = gamma,
                PriorK = priorK,
                HalfLifeDays = halfLife,
            };
            results.Add(ReplayEvaluator.Evaluate(events, settings));
        }

        return results.OrderByDescending(r => r.PersonalizedMrr).ToList();
    }

    // ---------------------------------------------------------------- побудова розділів

    private sealed record RatedOutfit(Guid ResponseId, int Rating, string ScorerVersion, double? ModelScore, double PersonalMultiplier);

    private static TriesReport BuildTries(IReadOnlyList<(Guid UserId, string ScorerVersion, int Position)> tries)
    {
        var positions = tries.GroupBy(t => t.Position).OrderBy(g => g.Key)
            .Select(g => new PositionStat(g.Key, g.Count(), (double)g.Count() / tries.Count))
            .ToList();

        return new TriesReport(
            tries.Count,
            tries.Select(t => t.UserId).Distinct().Count(),
            tries.GroupBy(t => t.ScorerVersion).ToDictionary(g => g.Key, g => g.Count()),
            positions,
            tries.Count == 0 ? null : tries.Average(t => (double)t.Position));
    }

    private static PromptsReport BuildPrompts(IReadOnlyList<(PromptStatus Status, int AskedCount)> prompts)
    {
        var asked = prompts.Count(p => p.AskedCount > 0);
        var answered = prompts.Count(p => p.Status == PromptStatus.Answered);
        return new PromptsReport(
            prompts.GroupBy(p => p.Status.ToString()).ToDictionary(g => g.Key, g => g.Count()),
            asked, answered, asked == 0 ? null : (double)answered / asked);
    }

    private static RatingsReport BuildRatings(IReadOnlyList<RatedOutfit> rated) => new(
        rated.Count,
        rated.Count == 0 ? null : rated.Average(r => (double)r.Rating),
        Enumerable.Range(1, 5).Select(star => rated.Count(r => r.Rating == star)).ToList());

    private static IReadOnlyList<TagStat> BuildTags(
        IReadOnlyList<RatedOutfit> rated,
        IReadOnlyList<(Guid ResponseId, string TagCode)> links,
        IReadOnlyDictionary<string, string> categories)
    {
        var byId = rated.ToDictionary(r => r.ResponseId);
        var low = Math.Max(1, rated.Count(r => r.Rating <= 3));

        return links
            .Where(l => byId.ContainsKey(l.ResponseId))
            .GroupBy(l => l.TagCode)
            .Select(g => new TagStat(
                g.Key, categories.GetValueOrDefault(g.Key, "Unknown"), g.Count(), (double)g.Count() / low,
                g.Average(l => (double)byId[l.ResponseId].Rating)))
            .OrderByDescending(t => t.Count).ThenBy(t => t.Code, StringComparer.Ordinal)
            .ToList();
    }

    private static IReadOnlyList<CategoryStat> BuildCategories(
        IReadOnlyList<RatedOutfit> rated,
        IReadOnlyList<(Guid ResponseId, string TagCode)> links,
        IReadOnlyDictionary<string, string> categories)
    {
        var byId = rated.ToDictionary(r => r.ResponseId);
        var low = Math.Max(1, rated.Count(r => r.Rating <= 3));

        // Відповідь рахується один раз на категорію, навіть якщо вибрано кілька тегів з неї
        return links
            .Where(l => byId.ContainsKey(l.ResponseId))
            .Select(l => (l.ResponseId, Category: categories.GetValueOrDefault(l.TagCode, "Unknown")))
            .Distinct()
            .GroupBy(x => x.Category)
            .Select(g => new CategoryStat(g.Key, g.Count(), (double)g.Count() / low))
            .OrderByDescending(c => c.Responses).ThenBy(c => c.Category, StringComparer.Ordinal)
            .ToList();
    }

    private static ModelCorrelationReport BuildCorrelation(IReadOnlyList<RatedOutfit> rated)
    {
        var withScore = rated.Where(r => r.ModelScore.HasValue).ToList();
        return new ModelCorrelationReport(
            CorrelationOf("all", withScore),
            withScore.GroupBy(r => r.ScorerVersion).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => CorrelationOf(g.Key, g.ToList())).ToList(),
            rated.Count - withScore.Count);
    }

    private static CorrelationRow CorrelationOf(string version, IReadOnlyList<RatedOutfit> rows)
    {
        var scores = rows.Select(r => r.ModelScore!.Value).ToList();
        var ratings = rows.Select(r => (double)r.Rating).ToList();

        // Терціли за скором моделі: монотонне зростання середньої оцінки видно простіше, ніж коефіцієнт
        var terciles = new List<TercileStat>();
        if (rows.Count >= 3)
        {
            var ordered = rows.OrderBy(r => r.ModelScore).ToList();
            var size = (int)Math.Ceiling(ordered.Count / 3.0);
            string[] labels = ["low model score", "mid model score", "high model score"];
            for (var i = 0; i < 3; i++)
            {
                var part = ordered.Skip(i * size).Take(size).ToList();
                terciles.Add(new TercileStat(labels[i], part.Count, part.Count == 0 ? null : part.Average(r => (double)r.Rating)));
            }
        }

        return new CorrelationRow(
            version, rows.Count, ReportMath.Pearson(scores, ratings), ReportMath.Spearman(scores, ratings),
            rows.Count == 0 ? null : scores.Average(), terciles);
    }

    private static IReadOnlyList<EffectBucket> BuildEffect(IReadOnlyList<RatedOutfit> rated)
    {
        EffectBucket Bucket(string label, Func<RatedOutfit, bool> predicate)
        {
            var part = rated.Where(predicate).ToList();
            return new EffectBucket(label, part.Count, part.Count == 0 ? null : part.Average(r => (double)r.Rating));
        }

        return
        [
            Bucket("multiplier lowered the score", r => r.PersonalMultiplier < 1 - NeutralBand),
            Bucket("neutral", r => Math.Abs(r.PersonalMultiplier - 1) <= NeutralBand),
            Bucket("multiplier raised the score", r => r.PersonalMultiplier > 1 + NeutralBand),
        ];
    }
}
