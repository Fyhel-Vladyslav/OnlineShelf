using OutfitOfferService.src.OutfitOfferService.Common.Models;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.Personalization;

/// <summary>
/// Множник образу з профілю: ln m_outfit = Σ_g w_g · mean_{f ∈ g} ln m_f по групах g = item, color, pattern, slot,
/// результат обмежується [Min, Max]. У середньому беруть участь усі ознаки образу, а ознака без запису в профілі дає
/// ln m = 0: нова річ нейтральна, а не ігнорується.
///
/// Ключі ознак мусять збігатися з PersonalizationService.FeatureKeys: образ дає кожну ознаку один раз (два сині
/// предмети це одне color:blue), віртуальна річ не дає item:, порожній другий колір ключа не дає, назви кольорів
/// у нижньому регістрі.
/// </summary>
public static class PersonalMultiplier
{
    public static double Compute(
        IReadOnlyList<WardrobeItem> items,
        PersonalProfile profile,
        Func<WardrobeItem, OutfitSlot> slotOf,
        PersonalizationOptions options)
    {
        if (profile.IsNeutral || items.Count == 0)
        {
            return 1.0;
        }

        var weights = options.GroupWeights;
        var multipliers = profile.Multipliers;

        var logMultiplier =
            weights.Item * MeanLog(multipliers, items.Where(i => !i.IsVirtual).Select(i => $"item:{i.Id:D}")) +
            weights.Color * MeanLog(multipliers, items.SelectMany(i => new[] { i.ColorMain, i.ColorSecond }).Select(ColorKey).OfType<string>()) +
            weights.Pattern * MeanLog(multipliers, items.Select(i => $"pattern:{i.AttributePattern}")) +
            weights.Slot * MeanLog(multipliers, items.Select(slotOf).Where(s => s != OutfitSlot.Unknown).Select(s => $"slot:{s}"));

        return Math.Clamp(Math.Exp(logMultiplier), options.MinMultiplier, options.MaxMultiplier);
    }

    private static string? ColorKey(string color)
    {
        var normalized = color.Trim().ToLowerInvariant();
        return normalized.Length == 0 ? null : $"color:{normalized}";
    }

    /// <summary>Середнє ln m по різних ключах групи; порожня група дає 0 (не впливає).</summary>
    private static double MeanLog(IReadOnlyDictionary<string, double> multipliers, IEnumerable<string> keys)
    {
        var distinct = keys.Distinct(StringComparer.Ordinal).ToList();
        if (distinct.Count == 0)
        {
            return 0;
        }

        return distinct.Average(key => multipliers.TryGetValue(key, out var m) && m > 0 ? Math.Log(m) : 0);
    }
}
