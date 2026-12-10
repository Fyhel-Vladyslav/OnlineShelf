namespace PersonalizationService.src.PersonalizationService.Repository.EfCore.Entities;

/// <summary>
/// Лічильники пари «користувач × ознака» (item:, color:, pattern:, slot:). Множник рахується при читанні.
/// Усі суми розпадаються: на момент UpdatedAt вони «свіжі», а далі множаться на 0.5^(Δt / HalfLifeDays).
/// </summary>
public class ProfileFeature
{
    public Guid UserId { get; set; }
    public string FeatureKey { get; set; } = string.Empty;

    /// <summary>c_f: у скількох «Спробую» вибраний образ містив ознаку.</summary>
    public double ChosenW { get; set; }

    /// <summary>e_f: очікувана кількість виборів ознаки лише за позицією (сума q_pos по показаних образах з нею).</summary>
    public double ExpectedW { get; set; }

    /// <summary>Сума оцінок образів з ознакою (сирих, 1–5) і їх кількість; центруються середнім користувача при читанні.</summary>
    public double RatingSum { get; set; }
    public double RatingN { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>Загальне для користувача: його оцінки (для середнього μ_u) і скільки «Спробую» враховано.</summary>
public class UserProfile
{
    public Guid UserId { get; set; }
    public double RatingSum { get; set; }
    public double RatingN { get; set; }

    /// <summary>Скільки «Спробую» враховано (без розпаду): для логів і діагностики.</summary>
    public int TryEventsCount { get; set; }

    public DateTime UpdatedAt { get; set; }
}
