namespace PersonalizationService.src.PersonalizationService.Host.Services;

/// <summary>Параметри поп-апу відгуку (початкові значення з плану; підбираються на даних).</summary>
public sealed class PersonalizationOptions
{
    public const string SectionName = "Personalization";

    /// <summary>
    /// Інтервали між показами за DismissStreak (0, 1, 2+): 3 → 7 → 14 днів. Перший елемент також
    /// відлік після відповіді.
    /// </summary>
    public int[] PopupIntervalsDays { get; set; } = [3, 7, 14];

    /// <summary>Не питати «як вийшло» одразу після кліку: образ ще не встигли вдягнути.</summary>
    public int MinDelayAfterTryHours { get; set; } = 24;

    /// <summary>Старші за це prompt'и не показуємо, вони стають Expired.</summary>
    public int PromptTtlDays { get; set; } = 14;

    /// <summary>Після стількох показів без відповіді prompt стає Expired.</summary>
    public int MaxAsksPerPrompt { get; set; } = 2;

    /// <summary>
    /// Скільки хвилин після підтвердження показу GET prompt повертає той самий prompt (перезапит react-query
    /// при фокусі чи ремаунті). Після цього непідтверджений prompt вважається неявно закритим.
    /// </summary>
    public int PromptReshowWindowMinutes { get; set; } = 60;

    // ---- Множники профілю (розділ «Як рахуються множники» плану)

    /// <summary>Вага позиції показу для q_pos (1-й, 2-й, …); далі <see cref="PositionWeightTail"/>.</summary>
    public double[] PositionWeights { get; set; } = [1.0, 0.7, 0.5, 0.4];

    public double PositionWeightTail { get; set; } = 0.3;

    /// <summary>k у lift = (c + k) / (e + k): початкова вага, що тримає lift біля 1.0 на малих даних.</summary>
    public double PriorK { get; set; } = 3;

    /// <summary>k_r у r = Σ(...) / (n + k_r): те саме для оцінок; також вага середнього 3.0 у згладженому середньому оцінок.</summary>
    public double RatingPriorK { get; set; } = 3;

    /// <summary>γ: наскільки сильно lift впливає на множник (m = exp(γ·ln lift + ρ·r)).</summary>
    public double Gamma { get; set; } = 0.5;

    /// <summary>ρ: вага оцінок у множнику.</summary>
    public double RatingWeight { get; set; } = 0.3;

    /// <summary>Усі лічильники профілю множаться на 0.5^(Δt / HalfLifeDays).</summary>
    public double HalfLifeDays { get; set; } = 60;

    public double MinMultiplier { get; set; } = 0.7;
    public double MaxMultiplier { get; set; } = 1.3;

    public TimeSpan MinDelayAfterTry => TimeSpan.FromHours(MinDelayAfterTryHours);
    public TimeSpan PromptTtl => TimeSpan.FromDays(PromptTtlDays);
    public TimeSpan ReshowWindow => TimeSpan.FromMinutes(PromptReshowWindowMinutes);

    public TimeSpan IntervalFor(int dismissStreak)
    {
        var days = PopupIntervalsDays.Length == 0 ? 3 : PopupIntervalsDays[Math.Clamp(dismissStreak, 0, PopupIntervalsDays.Length - 1)];
        return TimeSpan.FromDays(days);
    }
}
