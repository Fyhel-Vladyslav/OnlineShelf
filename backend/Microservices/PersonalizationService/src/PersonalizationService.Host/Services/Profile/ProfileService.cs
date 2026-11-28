using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;
using PersonalizationService.src.PersonalizationService.Repository.EfCore.Entities;

namespace PersonalizationService.src.PersonalizationService.Host.Services.Profile;

/// <summary>Готові множники для OutfitOfferService: ключ ознаки → множник (відсутній ключ = 1.0).</summary>
public sealed record ProfileSnapshot(IReadOnlyDictionary<string, double> Multipliers, int TryEventsCount)
{
    public static ProfileSnapshot Empty { get; } = new(new Dictionary<string, double>(), 0);
}

/// <summary>
/// Профіль користувача як лічильники «користувач × ознака» (profile_features) плюс загальне (user_profiles).
/// Множники рахуються при читанні, окремого кроку перерахунку немає.
///
/// Лічильники достроюються ліниво: при читанні профілю враховуються події «Спробую» та оцінки, прапор
/// ProfileApplied яких ще false. Так подія, збережена до появи профілю, і подія, збережена щойно, проходять одним
/// шляхом, а профіль можна перебудувати, очистивши таблиці й скинувши прапори. Одночасні читання одного
/// користувача серіалізуються advisory-блокуванням Postgres, тож подію не буде враховано двічі.
/// </summary>
public sealed class ProfileService(
    DataContext db,
    TimeProvider timeProvider,
    IOptions<PersonalizationOptions> options)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ProfileSnapshot> GetProfileAsync(Guid userId, CancellationToken ct)
    {
        await CatchUpAsync(userId, ct);

        var settings = options.Value;
        var now = timeProvider.GetUtcNow().UtcDateTime;

        var profile = await db.UserProfiles.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == userId, ct);
        if (profile is null)
        {
            return ProfileSnapshot.Empty;
        }

        var rows = await db.ProfileFeatures.AsNoTracking().Where(f => f.UserId == userId).ToListAsync(ct);

        // μ_u: середня оцінка користувача, розпавшись до зараз, згладжена до 3.0
        var profileDecay = ProfileMath.Decay(now - profile.UpdatedAt, settings.HalfLifeDays);
        var userMean = ProfileMath.SmoothedMeanRating(
            profile.RatingSum * profileDecay, profile.RatingN * profileDecay, settings.RatingPriorK);

        var multipliers = new Dictionary<string, double>(rows.Count);
        foreach (var row in rows)
        {
            var decay = ProfileMath.Decay(now - row.UpdatedAt, settings.HalfLifeDays);
            var multiplier = ProfileMath.Multiplier(
                row.ChosenW * decay, row.ExpectedW * decay, row.RatingSum * decay, row.RatingN * decay, userMean, settings);

            // Рівно 1.0 це те саме, що відсутній ключ: не роздуваємо відповідь
            if (Math.Abs(multiplier - 1.0) > 1e-9)
            {
                multipliers[row.FeatureKey] = multiplier;
            }
        }

        return new ProfileSnapshot(multipliers, profile.TryEventsCount);
    }

    // ---------------------------------------------------------------- катч-ап лічильників

    /// <summary>
    /// Враховує нові події й відповіді користувача вже зараз (викликається після «Спробую» і відповіді), щоб перше
    /// читання профілю при наступній генерації не платило за достроювання. GetProfile все одно достроює ліниво.
    /// </summary>
    public Task RefreshAsync(Guid userId, CancellationToken ct) => CatchUpAsync(userId, ct);

    private async Task CatchUpAsync(Guid userId, CancellationToken ct)
    {
        var pending = await db.TryEvents.AsNoTracking().AnyAsync(e => e.UserId == userId && !e.ProfileApplied, ct)
                      || await db.FeedbackResponses.AsNoTracking().AnyAsync(r => r.UserId == userId && !r.ProfileApplied, ct);
        if (!pending)
        {
            return;
        }

        // Блокування й транзакція лише в Postgres (у тестах з InMemory їх немає, а читання послідовні)
        var transactional = db.Database.IsNpgsql();
        await using var transaction = transactional ? await db.Database.BeginTransactionAsync(ct) : null;
        if (transactional)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({userId.ToString("D")}, 0))", ct);
        }

        // Після отримання блокування читаємо наново: паралельний запит міг уже все врахувати
        var events = await db.TryEvents
            .Where(e => e.UserId == userId && !e.ProfileApplied)
            .OrderBy(e => e.CreatedAt)
            .ToListAsync(ct);
        var responses = await db.FeedbackResponses
            .Where(r => r.UserId == userId && !r.ProfileApplied)
            .OrderBy(r => r.AnsweredAt)
            .ToListAsync(ct);

        if (events.Count == 0 && responses.Count == 0)
        {
            return;
        }

        var features = await db.ProfileFeatures.Where(f => f.UserId == userId).ToDictionaryAsync(f => f.FeatureKey, ct);
        var profile = await db.UserProfiles.FirstOrDefaultAsync(u => u.UserId == userId, ct);
        if (profile is null)
        {
            profile = new UserProfile { UserId = userId, UpdatedAt = events.Count > 0 ? events[0].CreatedAt : responses[0].AnsweredAt };
            db.UserProfiles.Add(profile);
        }

        var chosenOutfits = await LoadChosenOutfitsAsync(responses, ct);

        // Хронологічно: подія раніше за відповідь про неї, а розпад іде вперед у часі
        var timeline = events.Select(e => (At: e.CreatedAt, Order: 0, Event: e, Response: (FeedbackResponse?)null))
            .Concat(responses.Select(r => (At: r.AnsweredAt, Order: 1, Event: (TryEvent?)null, Response: (FeedbackResponse?)r)))
            .OrderBy(x => x.At).ThenBy(x => x.Order);

        foreach (var step in timeline)
        {
            if (step.Event is not null)
            {
                ApplyTryEvent(step.Event, profile, features);
            }
            else
            {
                ApplyResponse(step.Response!, chosenOutfits.GetValueOrDefault(step.Response!.Id), profile, features);
            }
        }

        await db.SaveChangesAsync(ct);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }
    }

    /// <summary>c_f і e_f: вибір ознак образу «Спробую» і очікування за позицією по всьому показаному набору.</summary>
    private void ApplyTryEvent(TryEvent tryEvent, UserProfile profile, Dictionary<string, ProfileFeature> features)
    {
        var settings = options.Value;
        var outfits = JsonSerializer.Deserialize<List<ShownOutfit>>(tryEvent.Shown, Json) ?? [];

        var deltas = ProfileMath.TryDeltas(outfits, tryEvent.ChosenOutfitKey, settings);
        if (deltas is not null)
        {
            foreach (var (key, delta) in deltas)
            {
                var row = Touch(features, profile.UserId, key, tryEvent.CreatedAt);
                row.ExpectedW += delta.Expected;
                row.ChosenW += delta.Chosen;
            }
        }

        DecayProfile(profile, tryEvent.CreatedAt);
        profile.TryEventsCount++;
        tryEvent.ProfileApplied = true;
    }

    /// <summary>Оцінка йде в ознаки образу, про який питали (r_f), і в загальне середнє користувача.</summary>
    private void ApplyResponse(
        FeedbackResponse response, ShownOutfit? outfit, UserProfile profile, Dictionary<string, ProfileFeature> features)
    {
        if (outfit is not null)
        {
            foreach (var key in FeatureKeys.For(outfit))
            {
                var row = Touch(features, profile.UserId, key, response.AnsweredAt);
                row.RatingSum += response.Rating;
                row.RatingN += 1;
            }
        }

        DecayProfile(profile, response.AnsweredAt);
        profile.RatingSum += response.Rating;
        profile.RatingN += 1;
        response.ProfileApplied = true;
    }

    /// <summary>Образ, про який дали відповідь, зі знімка події «Спробую» (Id відповіді → образ).</summary>
    private async Task<Dictionary<Guid, ShownOutfit>> LoadChosenOutfitsAsync(
        IReadOnlyList<FeedbackResponse> responses, CancellationToken ct)
    {
        if (responses.Count == 0)
        {
            return [];
        }

        var promptIds = responses.Select(r => r.PromptId).ToList();
        var sources = await db.FeedbackPrompts.AsNoTracking()
            .Where(p => promptIds.Contains(p.Id))
            .Join(db.TryEvents.AsNoTracking(), p => p.TryEventId, e => e.Id,
                (p, e) => new { PromptId = p.Id, p.OutfitKey, e.Shown })
            .ToListAsync(ct);

        var result = new Dictionary<Guid, ShownOutfit>();
        foreach (var response in responses)
        {
            var source = sources.FirstOrDefault(s => s.PromptId == response.PromptId);
            var outfit = source is null
                ? null
                : (JsonSerializer.Deserialize<List<ShownOutfit>>(source.Shown, Json) ?? []).FirstOrDefault(o => o.OutfitKey == source.OutfitKey);
            if (outfit is not null)
            {
                result[response.Id] = outfit;
            }
        }

        return result;
    }

    /// <summary>Рядок ознаки, розпавшийся до моменту at (запізнілі дані не розпадаються).</summary>
    private ProfileFeature Touch(Dictionary<string, ProfileFeature> features, Guid userId, string key, DateTime at)
    {
        if (!features.TryGetValue(key, out var row))
        {
            row = new ProfileFeature { UserId = userId, FeatureKey = key, UpdatedAt = at };
            features[key] = row;
            db.ProfileFeatures.Add(row);
            return row;
        }

        var decay = ProfileMath.Decay(at - row.UpdatedAt, options.Value.HalfLifeDays);
        row.ChosenW *= decay;
        row.ExpectedW *= decay;
        row.RatingSum *= decay;
        row.RatingN *= decay;
        if (at > row.UpdatedAt)
        {
            row.UpdatedAt = at;
        }

        return row;
    }

    private void DecayProfile(UserProfile profile, DateTime at)
    {
        var decay = ProfileMath.Decay(at - profile.UpdatedAt, options.Value.HalfLifeDays);
        profile.RatingSum *= decay;
        profile.RatingN *= decay;
        if (at > profile.UpdatedAt)
        {
            profile.UpdatedAt = at;
        }
    }
}
