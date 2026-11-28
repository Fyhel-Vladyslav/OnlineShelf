using PersonalizationService.src.PersonalizationService.Common.Models;

namespace PersonalizationService.src.PersonalizationService.Host.Services;

/// <summary>
/// Перевірка знімка «Спробую». Знімок приходить із клієнта (авторизації ще немає), тому тут лише структурні
/// перевірки: вибраний образ є в наборі, ключі збігаються з перерахованими з itemId, значення в розумних межах.
/// Підроблений, але самоузгоджений знімок це відомий ризик плану (відкрите питання 4).
/// </summary>
public static class TrySnapshotValidator
{
    public const int MaxOutfits = 20;
    public const int MaxItemsPerOutfit = 8;
    public const int MaxNameLength = 200;
    public const int MaxColorLength = 20;
    public const int MaxScorerVersionLength = 100;

    public static readonly IReadOnlySet<string> Slots = new HashSet<string>(StringComparer.Ordinal)
    {
        "Top", "Bottom", "FullBody", "Shoes", "Outerwear", "Accessory",
    };

    public static List<string> Validate(RecordTryRequest request)
    {
        var errors = new List<string>();

        if (request.UserId == Guid.Empty) errors.Add("UserId is required.");
        if (request.GenerationId == Guid.Empty) errors.Add("GenerationId is required.");
        if (string.IsNullOrWhiteSpace(request.ScorerVersion))
            errors.Add("ScorerVersion is required.");
        else if (request.ScorerVersion.Length > MaxScorerVersionLength)
            errors.Add($"ScorerVersion must be at most {MaxScorerVersionLength} characters.");

        if (request.Outfits.Count is < 1 or > MaxOutfits)
        {
            errors.Add($"Outfits must contain from 1 to {MaxOutfits} outfits.");
            return errors;
        }

        if (!request.Outfits.Any(o => o.OutfitKey == request.ChosenOutfitKey))
            errors.Add("ChosenOutfitKey is not present in Outfits.");

        if (request.Outfits.Select(o => o.OutfitKey).Distinct().Count() != request.Outfits.Count)
            errors.Add("Outfits must have distinct outfit keys.");

        if (request.Outfits.Select(o => o.Position).Distinct().Count() != request.Outfits.Count)
            errors.Add("Outfits must have distinct positions.");

        for (var i = 0; i < request.Outfits.Count; i++)
        {
            ValidateOutfit(request.Outfits[i], $"Outfits[{i}]", request.Outfits.Count, errors);
        }

        return errors;
    }

    private static void ValidateOutfit(ShownOutfit outfit, string path, int count, List<string> errors)
    {
        if (outfit.Position < 1 || outfit.Position > count)
            errors.Add($"{path}.Position must be from 1 to {count}.");

        if (!double.IsFinite(outfit.FinalScore))
            errors.Add($"{path}.FinalScore must be a finite number.");

        if (outfit.ModelScore is { } modelScore && !double.IsFinite(modelScore))
            errors.Add($"{path}.ModelScore must be a finite number.");

        if (!double.IsFinite(outfit.PersonalMultiplier) || outfit.PersonalMultiplier <= 0)
            errors.Add($"{path}.PersonalMultiplier must be a positive finite number.");

        if (outfit.Items.Count < 2 || outfit.Items.Count > MaxItemsPerOutfit)
        {
            errors.Add($"{path}.Items must contain from 2 to {MaxItemsPerOutfit} items.");
            return;
        }

        if (outfit.Items.Select(i => i.ItemId).Distinct().Count() != outfit.Items.Count || outfit.Items.Any(i => i.ItemId == Guid.Empty))
        {
            errors.Add($"{path}.Items must have distinct non-empty ItemId values.");
        }
        else if (outfit.OutfitKey != OutfitKey.Compute(outfit.Items.Select(i => i.ItemId)))
        {
            errors.Add($"{path}.OutfitKey does not match the item ids.");
        }

        for (var j = 0; j < outfit.Items.Count; j++)
        {
            var item = outfit.Items[j];
            var itemPath = $"{path}.Items[{j}]";

            if (!Slots.Contains(item.Slot))
                errors.Add($"{itemPath}.Slot must be one of: {string.Join(", ", Slots)}.");
            if (item.Name.Length > MaxNameLength)
                errors.Add($"{itemPath}.Name must be at most {MaxNameLength} characters.");
            if (item.ColorMain.Length > MaxColorLength || item.ColorSecond.Length > MaxColorLength)
                errors.Add($"{itemPath} colors must be at most {MaxColorLength} characters.");
            if (item.Pattern < 0)
                errors.Add($"{itemPath}.Pattern must not be negative.");
        }
    }

    /// <summary>Нормалізація перед збереженням: кольори в нижньому регістрі без пробілів (ключі ознак `color:` чутливі до написання).</summary>
    public static RecordTryRequest Normalize(RecordTryRequest request) => request with
    {
        ScorerVersion = request.ScorerVersion.Trim(),
        Outfits = request.Outfits
            .Select(o => o with
            {
                Items = o.Items
                    .Select(i => i with
                    {
                        Name = i.Name.Trim(),
                        ColorMain = i.ColorMain.Trim().ToLowerInvariant(),
                        ColorSecond = i.ColorSecond.Trim().ToLowerInvariant(),
                    })
                    .ToList(),
            })
            .OrderBy(o => o.Position)
            .ToList(),
    };
}
