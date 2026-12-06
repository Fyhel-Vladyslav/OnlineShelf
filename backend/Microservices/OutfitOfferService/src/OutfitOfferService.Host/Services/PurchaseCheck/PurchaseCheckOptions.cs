namespace OutfitOfferService.src.OutfitOfferService.Host.Services.PurchaseCheck;

/// <summary>Налаштування перевірки покупки (секція PurchaseCheck).</summary>
public sealed class PurchaseCheckOptions
{
    public const string SectionName = "PurchaseCheck";

    /// <summary>Розмір топу, у який порівнюються образи з кандидатом і без нього (не більше OutfitGeneration:MaxTopN).</summary>
    public int TopK { get; set; } = 20;

    /// <summary>
    /// Косинусна схожість з річчю гардероба того ж слота, від якої кандидат показується як «схожа річ».
    /// Не калібрований (фаза 4 плану): до калібрування UI подає це як «схожі речі», а не як твердження.
    /// </summary>
    public double DuplicateThreshold { get; set; } = 0.85;

    /// <summary>Скільки образів з кандидатом повертати.</summary>
    public int MaxOutfits { get; set; } = 3;

    /// <summary>Скільки схожих речей повертати.</summary>
    public int MaxDuplicates { get; set; } = 3;

    public long MaxPhotoBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>Скільки тримати в пам'яті результат розбору фото (за хешем), щоб зміна типу не викликала Parse вдруге.</summary>
    public int CacheMinutes { get; set; } = 10;

    /// <summary>Запитів на хвилину на користувача: один запит це два проходи Parse і дві генерації.</summary>
    public int ThrottlePerMinute { get; set; } = 10;
}
