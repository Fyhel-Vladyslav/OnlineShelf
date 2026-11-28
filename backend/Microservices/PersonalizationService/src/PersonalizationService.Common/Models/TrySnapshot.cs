namespace PersonalizationService.src.PersonalizationService.Common.Models;

/// <summary>Річ показаного образу. Для віртуальної речі (Gap Analysis) ItemId це Id речі еталону, а не гардероба.</summary>
public sealed record ShownItem
{
    public Guid ItemId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Slot { get; init; } = string.Empty;
    public string ColorMain { get; init; } = string.Empty;
    public string ColorSecond { get; init; } = string.Empty;
    public int Pattern { get; init; }
    public bool IsVirtual { get; init; }
}

/// <summary>Образ із показаного набору. Position 1-based, у порядку показу.</summary>
public sealed record ShownOutfit
{
    public string OutfitKey { get; init; } = string.Empty;
    public int Position { get; init; }
    public double FinalScore { get; init; }
    public double PersonalMultiplier { get; init; } = 1.0;

    /// <summary>Сирий скор моделі до множника й бонусу еталонів (OutfitOfferService, фаза 4); для моніторингу. Необов'язковий.</summary>
    public double? ModelScore { get; init; }
    public List<ShownItem> Items { get; init; } = [];
}

/// <summary>Тіло «Спробую»: увесь показаний набір і вибраний у ньому образ. Ембедингів у знімку немає.</summary>
public sealed record RecordTryRequest
{
    /// <summary>Тимчасово з тіла запиту: коли додамо JWT, userId братиметься з токена.</summary>
    public Guid UserId { get; init; }
    public Guid GenerationId { get; init; }
    public string ScorerVersion { get; init; } = string.Empty;
    public string ChosenOutfitKey { get; init; } = string.Empty;
    public List<ShownOutfit> Outfits { get; init; } = [];
}
