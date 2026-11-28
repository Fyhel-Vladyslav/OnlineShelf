using OutfitOfferService.src.OutfitOfferService.Common.Models;

namespace OutfitOfferService.src.OutfitOfferService.Common.Interfaces;

/// <summary>Профіль користувача для персоналізації скору. Реалізація за замовчуванням ходить у PersonalizationService по gRPC.</summary>
public interface IPersonalizationProfileProvider
{
    /// <summary>Кидає виняток, якщо профіль недоступний чи вичерпано дедлайн: вирішувати про fallback має викликач.</summary>
    Task<PersonalProfile> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Профіль поточної генерації. Оркестратор орендує його на час генерації, а <c>PersonalizedOutfitScorer</c> читає:
/// <see cref="IOutfitScorer"/> про користувача не знає. Без оренди (Gap Analysis, прогрів) скор не персоналізується.
/// </summary>
public interface IPersonalizationContext
{
    PersonalProfile? Profile { get; }

    /// <summary>Встановлює профіль до знищення результату; null лишає скор неперсоналізованим.</summary>
    IDisposable Lease(PersonalProfile? profile);
}
