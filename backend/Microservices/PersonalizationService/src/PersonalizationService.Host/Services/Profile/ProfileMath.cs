using PersonalizationService.src.PersonalizationService.Common.Models;

namespace PersonalizationService.src.PersonalizationService.Host.Services.Profile;

/// <summary>
/// Ключі ознак образу: item:{guid}, color:{назва}, pattern:{int}, slot:{Slot}. Образ дає кожну ознаку один раз
/// (наявність, а не кількість): два сині предмети це одне color:blue. Віртуальна річ (Gap Analysis) не дає item:,
/// але дає color:, pattern: і slot:. Порожній другий колір ключа не дає.
/// </summary>
public static class FeatureKeys
{
    public const string ItemPrefix = "item:";
    public const string ColorPrefix = "color:";
    public const string PatternPrefix = "pattern:";
    public const string SlotPrefix = "slot:";

    public static HashSet<string> For(ShownOutfit outfit)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in outfit.Items)
        {
            if (!item.IsVirtual)
            {
                keys.Add(ItemPrefix + item.ItemId.ToString("D"));
            }

            AddColor(keys, item.ColorMain);
            AddColor(keys, item.ColorSecond);
            keys.Add(PatternPrefix + item.Pattern);
            keys.Add(SlotPrefix + item.Slot);
        }

        return keys;
    }

    private static void AddColor(HashSet<string> keys, string color)
    {
        var normalized = color.Trim().ToLowerInvariant();
        if (normalized.Length > 0)
        {
            keys.Add(ColorPrefix + normalized);
        }
    }
}

/// <summary>Формули профілю без побічних ефектів (див. PLAN_05, розділ «Як рахуються множники»).</summary>
public static class ProfileMath
{
    /// <summary>Середня оцінка, до якої стягуємо користувача без даних (оцінки 1–5).</summary>
    public const double NeutralRating = 3.0;

    /// <summary>
    /// q_pos: частка кожного образу набору за позицією, Σ q = 1. Це очікувана ймовірність вибору образу, якби
    /// користувач вибирав лише за позицією (верхні образи й так обирають частіше).
    /// </summary>
    public static double[] PositionShares(IReadOnlyList<ShownOutfit> outfits, PersonalizationOptions options)
    {
        var weights = outfits.Select(o => PositionWeight(o.Position, options)).ToArray();
        var total = weights.Sum();
        return weights.Select(w => w / total).ToArray();
    }

    public static double PositionWeight(int position, PersonalizationOptions options) =>
        position >= 1 && position <= options.PositionWeights.Length
            ? options.PositionWeights[position - 1]
            : options.PositionWeightTail;

    /// <summary>
    /// Внесок однієї події «Спробую» в лічильники: для кожної ознаки показаного набору c (1, якщо вибраний образ її
    /// містить) і e (сума q_pos образів з нею). null, якщо вибраного образу немає в наборі.
    /// Єдине місце цієї арифметики: нею користуються і живий профіль, і replay-оцінка параметрів.
    /// </summary>
    public static Dictionary<string, (double Chosen, double Expected)>? TryDeltas(
        IReadOnlyList<ShownOutfit> outfits, string chosenOutfitKey, PersonalizationOptions options)
    {
        var chosen = outfits.FirstOrDefault(o => o.OutfitKey == chosenOutfitKey);
        if (chosen is null)
        {
            return null;
        }

        var shares = PositionShares(outfits, options);
        var expected = new Dictionary<string, double>(StringComparer.Ordinal);
        for (var i = 0; i < outfits.Count; i++)
        {
            foreach (var key in FeatureKeys.For(outfits[i]))
            {
                expected[key] = expected.GetValueOrDefault(key) + shares[i];
            }
        }

        var chosenKeys = FeatureKeys.For(chosen);
        return expected.ToDictionary(kv => kv.Key, kv => (chosenKeys.Contains(kv.Key) ? 1.0 : 0.0, kv.Value));
    }

    /// <summary>
    /// Множник образу за ключами його ознак (як PersonalMultiplier в OutfitOfferService): ln m = Σ_g mean_{f ∈ g} ln m_f
    /// по групах item/color/pattern/slot з вагами 1, ознака без запису дає 0, результат у [Min, Max].
    /// </summary>
    public static double OutfitMultiplier(
        IReadOnlyCollection<string> featureKeys, IReadOnlyDictionary<string, double> multipliers, PersonalizationOptions options)
    {
        if (multipliers.Count == 0)
        {
            return 1.0;
        }

        double logMultiplier = 0;
        foreach (var prefix in new[] { FeatureKeys.ItemPrefix, FeatureKeys.ColorPrefix, FeatureKeys.PatternPrefix, FeatureKeys.SlotPrefix })
        {
            var group = featureKeys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            if (group.Count > 0)
            {
                logMultiplier += group.Average(k => multipliers.TryGetValue(k, out var m) && m > 0 ? Math.Log(m) : 0);
            }
        }

        return Math.Clamp(Math.Exp(logMultiplier), options.MinMultiplier, options.MaxMultiplier);
    }

    /// <summary>Множник розпаду для лічильника, який не оновлювався elapsed; від'ємний час (запізнілі дані) не розпадається.</summary>
    public static double Decay(TimeSpan elapsed, double halfLifeDays) =>
        elapsed <= TimeSpan.Zero ? 1.0 : Math.Pow(0.5, elapsed.TotalDays / halfLifeDays);

    /// <summary>lift = (c + k) / (e + k): >1, якщо ознаку обирали частіше, ніж за одною лише позицією.</summary>
    public static double Lift(double chosen, double expected, double priorK) => (chosen + priorK) / (expected + priorK);

    /// <summary>Згладжене середнє оцінок користувача: без оцінок 3.0, з багатьма наближається до справжнього середнього.</summary>
    public static double SmoothedMeanRating(double ratingSum, double ratingN, double priorK) =>
        (ratingSum + priorK * NeutralRating) / (ratingN + priorK);

    /// <summary>
    /// r_f = Σ (оцінка − μ_u)/2 / (n_f + k_r) у межах [−1, 1]. Оцінки центруються середнім користувача μ_u: оцінюються
    /// лише образи, які він сам обрав, тож без цього всі універсальні ознаки (slot:Top) просто піднімалися б.
    /// </summary>
    public static double RatingSignal(double ratingSum, double ratingN, double userMeanRating, double ratingPriorK)
    {
        var signal = (ratingSum - ratingN * userMeanRating) / 2 / (ratingN + ratingPriorK);
        return Math.Clamp(signal, -1.0, 1.0);
    }

    /// <summary>m_f = clamp(exp(γ·ln lift + ρ·r), Min, Max). Без даних lift = 1, r = 0, m = 1.</summary>
    public static double Multiplier(
        double chosen, double expected, double ratingSum, double ratingN, double userMeanRating, PersonalizationOptions options)
    {
        var lift = Lift(chosen, expected, options.PriorK);
        var rating = RatingSignal(ratingSum, ratingN, userMeanRating, options.RatingPriorK);
        var multiplier = Math.Exp(options.Gamma * Math.Log(lift) + options.RatingWeight * rating);
        return Math.Clamp(multiplier, options.MinMultiplier, options.MaxMultiplier);
    }
}
