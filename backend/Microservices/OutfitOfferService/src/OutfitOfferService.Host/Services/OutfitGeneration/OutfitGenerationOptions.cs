namespace OutfitOfferService.src.OutfitOfferService.Host.Services.OutfitGeneration;

public sealed class OutfitGenerationOptions
{
    public const string SectionName = "OutfitGeneration";

    /// <summary>Скільки часткових образів лишається після кожного кроку beam search.</summary>
    public int BeamWidth { get; set; } = 20;

    /// <summary>Скільки кандидатів першого слота беремо в пошук (обулені, бо на першому кроці ще нема що оцінювати).</summary>
    public int MaxFirstSlotCandidates { get; set; } = 50;

    /// <summary>
    /// Версія моделі скорера, яку OfferService віддає у відповіді генерації (для знімка «Спробую»).
    /// OutfitNetworkService версії не повертає, тому її задають вручну разом із заміною Models/*.onnx.
    /// </summary>
    public string ScorerModelVersion { get; set; } = "unversioned";

    public int DefaultTopN { get; set; } = 5;
    public int MaxTopN { get; set; } = 20;

    /// <summary>
    /// Різноманітність топу: скор кандидата множиться на це значення за кожне повторне використання речі,
    /// яка вже є в обраних образах (закріплені речі не враховуються). 1 — топ просто за скором.
    /// </summary>
    public double DiversityPenalty { get; set; } = 0.9;

    /// <summary>
    /// β бонусу схожості з еталонами дизайнера (фаза 5): скор множиться на (1 + β × схожість). 0 вимикає бонус.
    /// Стартове значення з плану; підбирається на реальних схвалених еталонах.
    /// </summary>
    public double ReferenceBonusBeta { get; set; } = 0.05;

    /// <summary>
    /// Скільки найкращих кандидатів за базовим скором отримують бонус. Решта не змінюється: бонус міняє лише
    /// порядок у верхній частині, а вартість розрахунку зростає з кількістю кандидатів.
    /// </summary>
    public int ReferenceBonusTopCandidates { get; set; } = 50;

    /// <summary>Прогрівати шлях генерації у фоні після старту, щоб перший запит не платив за холодний старт.</summary>
    public bool WarmupOnStartup { get; set; } = true;

    /// <summary>Скільки разів пробувати прогрів, якщо ShelfsService чи OutfitNetworkService ще стартують.</summary>
    public int WarmupMaxAttempts { get; set; } = 30;

    public double WarmupRetryDelaySeconds { get; set; } = 2;

    /// <summary>Допустима відстань (у фазах 1..12) між сезоном речі та поточним сезоном.</summary>
    public int SeasonTolerance { get; set; } = 2;

    /// <summary>Нижче цієї температури верхній одяг обов'язковий.</summary>
    public double OuterwearRequiredBelowCelsius { get; set; } = 12;

    /// <summary>Вище цієї температури верхній одяг не пропонується.</summary>
    public double OuterwearForbiddenAboveCelsius { get; set; } = 22;

    /// <summary>Мапінг назви слота (OutfitSlot) → ключі AttributeType з довідника ShelfsService.</summary>
    public Dictionary<string, int[]> Slots { get; set; } = new();
}
