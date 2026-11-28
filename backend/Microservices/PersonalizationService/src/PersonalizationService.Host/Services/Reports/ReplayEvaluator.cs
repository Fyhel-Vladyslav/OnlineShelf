using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Host.Services.Profile;

namespace PersonalizationService.src.PersonalizationService.Host.Services.Reports;

public sealed record ReplayEvent(Guid UserId, DateTime At, string ChosenOutfitKey, IReadOnlyList<ShownOutfit> Outfits);

/// <summary>Підсумок одного прогону replay для набору параметрів. MRR це середнє 1/ранг вибраного образу в показаному наборі.</summary>
public sealed record ReplayResult(
    double Gamma,
    double PriorK,
    double HalfLifeDays,
    int Evaluated,
    double BaselineTop1,
    double PersonalizedTop1,
    double BaselineMrr,
    double PersonalizedMrr);

/// <summary>
/// Офлайн-оцінка параметрів множників (проквенційна): події кожного користувача програються за часом, а перед
/// кожною подією образи показаного набору ранжуються за базовим скором і за базовим × множник образу з профілю,
/// побудованого лише з ПОПЕРЕДНІХ подій цього користувача. Чим вище MRR/top-1 персоналізованого рангу над базовим, тим
/// краще параметри передбачають вибір. Враховується лише вибір («Спробую»): оцінки (ρ) у replay не беруть участі.
/// Базовий скор це ModelScore зі знімка, а якщо його немає, FinalScore / PersonalMultiplier.
/// </summary>
public static class ReplayEvaluator
{
    private sealed class Counters
    {
        public double Chosen, Expected;
        public DateTime UpdatedAt;
    }

    public static ReplayResult Evaluate(IEnumerable<ReplayEvent> events, PersonalizationOptions options)
    {
        var evaluated = 0;
        double baselineTop1 = 0, personalizedTop1 = 0, baselineMrr = 0, personalizedMrr = 0;

        foreach (var userEvents in events.GroupBy(e => e.UserId))
        {
            var counters = new Dictionary<string, Counters>(StringComparer.Ordinal);

            foreach (var ev in userEvents.OrderBy(e => e.At))
            {
                if (counters.Count > 0 && ev.Outfits.Count >= 2 && ev.Outfits.Any(o => o.OutfitKey == ev.ChosenOutfitKey))
                {
                    var multipliers = MultipliersAt(counters, ev.At, options);

                    var baseScores = ev.Outfits.Select(BaseScore).ToList();
                    var personalScores = ev.Outfits
                        .Select((o, i) => baseScores[i] * ProfileMath.OutfitMultiplier(FeatureKeys.For(o), multipliers, options))
                        .ToList();

                    var chosenIndex = ev.Outfits.ToList().FindIndex(o => o.OutfitKey == ev.ChosenOutfitKey);
                    var baselineRank = RankOf(chosenIndex, baseScores);
                    var personalizedRank = RankOf(chosenIndex, personalScores);

                    evaluated++;
                    baselineTop1 += baselineRank == 1 ? 1 : 0;
                    personalizedTop1 += personalizedRank == 1 ? 1 : 0;
                    baselineMrr += 1.0 / baselineRank;
                    personalizedMrr += 1.0 / personalizedRank;
                }

                Apply(counters, ev, options);
            }
        }

        double Mean(double sum) => evaluated == 0 ? 0 : sum / evaluated;
        return new ReplayResult(
            options.Gamma, options.PriorK, options.HalfLifeDays, evaluated,
            Mean(baselineTop1), Mean(personalizedTop1), Mean(baselineMrr), Mean(personalizedMrr));
    }

    public static double BaseScore(ShownOutfit outfit) =>
        outfit.ModelScore ?? (outfit.PersonalMultiplier > 0 ? outfit.FinalScore / outfit.PersonalMultiplier : outfit.FinalScore);

    /// <summary>1-based ранг образу за спаданням скору; при рівності вищий той, що йшов раніше в показі.</summary>
    private static int RankOf(int index, IReadOnlyList<double> scores)
    {
        var rank = 1;
        for (var i = 0; i < scores.Count; i++)
        {
            if (i != index && (scores[i] > scores[index] || (scores[i] == scores[index] && i < index)))
            {
                rank++;
            }
        }

        return rank;
    }

    private static Dictionary<string, double> MultipliersAt(Dictionary<string, Counters> counters, DateTime at, PersonalizationOptions options)
    {
        var result = new Dictionary<string, double>(counters.Count, StringComparer.Ordinal);
        foreach (var (key, c) in counters)
        {
            var decay = ProfileMath.Decay(at - c.UpdatedAt, options.HalfLifeDays);
            result[key] = ProfileMath.Multiplier(c.Chosen * decay, c.Expected * decay, 0, 0, ProfileMath.NeutralRating, options);
        }

        return result;
    }

    private static void Apply(Dictionary<string, Counters> counters, ReplayEvent ev, PersonalizationOptions options)
    {
        var deltas = ProfileMath.TryDeltas(ev.Outfits, ev.ChosenOutfitKey, options);
        if (deltas is null)
        {
            return;
        }

        foreach (var (key, delta) in deltas)
        {
            if (!counters.TryGetValue(key, out var c))
            {
                counters[key] = c = new Counters { UpdatedAt = ev.At };
            }

            var decay = ProfileMath.Decay(ev.At - c.UpdatedAt, options.HalfLifeDays);
            c.Chosen = c.Chosen * decay + delta.Chosen;
            c.Expected = c.Expected * decay + delta.Expected;
            if (ev.At > c.UpdatedAt)
            {
                c.UpdatedAt = ev.At;
            }
        }
    }
}
