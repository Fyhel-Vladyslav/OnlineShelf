namespace OutfitOfferService.src.OutfitOfferService.Host.Services.Personalization;

/// <summary>Персональні множники скору (PLAN_05, фаза 4). Профіль рахує PersonalizationService, тут лише застосування.</summary>
public sealed class PersonalizationOptions
{
    public const string SectionName = "Personalization";

    /// <summary>false повністю вимикає персоналізацію (профіль навіть не запитується).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Дедлайн gRPC-виклику профілю. Вичерпаний дедлайн це fallback на нейтральні множники з попередженням.</summary>
    public int ProfileTimeoutMs { get; set; } = 300;

    /// <summary>Межі множника образу (ті самі, що й у PersonalizationService для множника ознаки).</summary>
    public double MinMultiplier { get; set; } = 0.7;
    public double MaxMultiplier { get; set; } = 1.3;

    public GroupWeightsOptions GroupWeights { get; set; } = new();

    public TimeSpan ProfileTimeout => TimeSpan.FromMilliseconds(ProfileTimeoutMs);
}

/// <summary>w_g у ln m_outfit = Σ w_g · mean ln m_f по групах ознак.</summary>
public sealed class GroupWeightsOptions
{
    public double Item { get; set; } = 1;
    public double Color { get; set; } = 1;
    public double Pattern { get; set; } = 1;
    public double Slot { get; set; } = 1;
}
