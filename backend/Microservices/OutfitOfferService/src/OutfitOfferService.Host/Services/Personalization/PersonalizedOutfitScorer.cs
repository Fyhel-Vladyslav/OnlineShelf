using Microsoft.Extensions.Options;
using OutfitOfferService.src.OutfitOfferService.Common.Interfaces;
using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Host.Services.OutfitGeneration;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.Personalization;

/// <summary>
/// Декоратор над скорером моделі: FinalScore = ModelScore × m_outfit. Стоїть усередині beam search, тож відсікання
/// кандидатів уже бачить персоналізований скор; бонус еталонів і штраф за повтор лишаються після нього.
/// Без профілю в контексті (Gap Analysis, прогрів, збій профілю) прозорий.
/// </summary>
public sealed class PersonalizedOutfitScorer(
    IOutfitScorer inner,
    IPersonalizationContext context,
    ISlotResolver slotResolver,
    IOptions<PersonalizationOptions> options) : IOutfitScorer
{
    public async Task<IReadOnlyList<OutfitScore>> ScoreAsync(
        IReadOnlyList<IReadOnlyList<WardrobeItem>> outfits,
        CancellationToken cancellationToken = default)
    {
        var scores = await inner.ScoreAsync(outfits, cancellationToken);

        var profile = context.Profile;
        if (profile is null || profile.IsNeutral)
        {
            return scores;
        }

        var settings = options.Value;
        var personalized = new List<OutfitScore>(scores.Count);
        for (var i = 0; i < scores.Count; i++)
        {
            var multiplier = PersonalMultiplier.Compute(
                outfits[i], profile, item => slotResolver.Resolve(item.AttributeType), settings);

            personalized.Add(scores[i] with
            {
                FinalScore = scores[i].FinalScore * multiplier,
                PersonalMultiplier = multiplier,
                ModelScore = scores[i].RawModelScore,
            });
        }

        return personalized;
    }
}

/// <summary>Scoped-контекст: профіль поточної генерації, який орендує оркестратор.</summary>
public sealed class PersonalizationContext : IPersonalizationContext
{
    public PersonalProfile? Profile { get; private set; }

    public IDisposable Lease(PersonalProfile? profile)
    {
        Profile = profile;
        return new Release(this);
    }

    private sealed class Release(PersonalizationContext owner) : IDisposable
    {
        public void Dispose() => owner.Profile = null;
    }
}
