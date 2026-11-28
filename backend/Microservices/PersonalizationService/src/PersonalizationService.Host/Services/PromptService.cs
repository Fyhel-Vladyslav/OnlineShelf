using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;
using PersonalizationService.src.PersonalizationService.Repository.EfCore.Entities;

namespace PersonalizationService.src.PersonalizationService.Host.Services;

public enum PromptOutcome { Ok, NotFound, Conflict, Invalid }

public sealed record PromptResult<T>(PromptOutcome Outcome, T? Value = default, IReadOnlyList<string>? Errors = null)
{
    public static PromptResult<T> Ok(T value) => new(PromptOutcome.Ok, value);
    public static PromptResult<T> NotFound() => new(PromptOutcome.NotFound);
    public static PromptResult<T> Conflict(string message) => new(PromptOutcome.Conflict, Errors: [message]);
    public static PromptResult<T> Invalid(IReadOnlyList<string> errors) => new(PromptOutcome.Invalid, Errors: errors);
}

/// <summary>Образ, про який питаємо. Картинки речей фронтенд бере з ShelfsService за itemId.</summary>
public sealed record PromptView(Guid PromptId, DateTime TryAt, IReadOnlyList<ShownItem> Items);

public sealed record ShownAck(Guid PromptId, PromptStatus Status, int AskedCount, DateTime? NextAllowedAt);

public sealed record DismissAck(Guid PromptId, PromptStatus Status);

public sealed record AnswerAck(Guid PromptId, Guid ResponseId, Guid UserId);

/// <summary>
/// Поп-ап відгуку: коли питати і що з відповіддю. Стан живе в БД (feedback_prompts, prompt_schedule).
///
/// GET prompt лише читає (окрім створення prompt'ів для нових подій «Спробую»): інакше перезапит react-query
/// отримав би 204 і поп-ап зник би. Факт показу фіксує окремий виклик <see cref="MarkShownAsync"/>.
/// Prompt, показаний довше за ReshowWindow тому і без відповіді, вважається неявно закритим: це враховується,
/// коли користувачу показують наступний prompt (DismissStreak++, інтервал 3 → 7 → 14 днів).
/// </summary>
public sealed class PromptService(DataContext db, TimeProvider timeProvider, IOptions<PersonalizationOptions> options)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    // ---------------------------------------------------------------- GET prompt

    /// <summary>Prompt для показу або null (тоді 204).</summary>
    public async Task<PromptView?> GetPromptAsync(Guid userId, CancellationToken ct)
    {
        var settings = options.Value;
        var now = Now;

        await MaterializeAsync(userId, now, ct);

        var ttlStart = now - settings.PromptTtl;

        // Prompt, який щойно показали: повертаємо його ж (перезапит із того самого екрана), графік не перевіряємо
        var reshowAfter = now - settings.ReshowWindow;
        var current = await db.FeedbackPrompts.AsNoTracking()
            .Where(p => p.UserId == userId && p.Status == PromptStatus.Shown
                        && p.ShownAt > reshowAfter && p.CreatedAt >= ttlStart)
            .OrderByDescending(p => p.ShownAt)
            .FirstOrDefaultAsync(ct);
        if (current is not null)
        {
            return await ToViewAsync(current, ct);
        }

        var schedule = await db.PromptSchedules.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, ct);
        if (schedule?.NextAllowedAt > now)
        {
            return null;
        }

        // Найновіший з підходящих: достатньо старий (MinDelayAfterTry), ще не протермінований (TTL), не вичерпав покази.
        // Shown тут уже «застарілий» (свіжий повернувся вище), тобто користувач його проігнорував.
        var eligibleBefore = now - settings.MinDelayAfterTry;
        var candidate = await db.FeedbackPrompts.AsNoTracking()
            .Where(p => p.UserId == userId
                        && (p.Status == PromptStatus.Pending || p.Status == PromptStatus.Shown || p.Status == PromptStatus.Dismissed)
                        && p.AskedCount < settings.MaxAsksPerPrompt
                        && p.CreatedAt >= ttlStart && p.CreatedAt <= eligibleBefore)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(ct);

        return candidate is null ? null : await ToViewAsync(candidate, ct);
    }

    /// <summary>
    /// Один prompt на одну подію «Спробую» (створюється при першому GET після події, тож події, збережені до
    /// появи prompt'ів, підхоплюються так само). Правило: не питати двічі про той самий образ у вікні TTL.
    /// Старі непоказані prompt'и стають Expired.
    /// </summary>
    private async Task MaterializeAsync(Guid userId, DateTime now, CancellationToken ct)
    {
        var ttl = options.Value.PromptTtl;
        var ttlStart = now - ttl;

        var events = await db.TryEvents.AsNoTracking()
            .Where(e => e.UserId == userId && e.CreatedAt >= ttlStart
                        && !db.FeedbackPrompts.Any(p => p.TryEventId == e.Id))
            .OrderBy(e => e.CreatedAt)
            .Select(e => new { e.Id, e.ChosenOutfitKey, e.CreatedAt })
            .ToListAsync(ct);

        if (events.Count > 0)
        {
            var known = await db.FeedbackPrompts.AsNoTracking()
                .Where(p => p.UserId == userId && p.CreatedAt >= ttlStart - ttl)
                .Select(p => new { p.OutfitKey, p.CreatedAt })
                .ToListAsync(ct);
            var seen = known.Select(k => (k.OutfitKey, k.CreatedAt)).ToList();

            foreach (var e in events)
            {
                var asked = seen.Any(s => s.OutfitKey == e.ChosenOutfitKey
                                          && s.CreatedAt >= e.CreatedAt - ttl && s.CreatedAt <= e.CreatedAt);
                if (asked)
                {
                    continue;
                }

                db.FeedbackPrompts.Add(new FeedbackPrompt
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    TryEventId = e.Id,
                    OutfitKey = e.ChosenOutfitKey,
                    Status = PromptStatus.Pending,
                    CreatedAt = e.CreatedAt,
                });
                seen.Add((e.ChosenOutfitKey, e.CreatedAt));
            }
        }

        // Shown не чіпаємо: його неявне закриття має спочатку потрапити в DismissStreak (див. ResolveStaleShown)
        var stale = await db.FeedbackPrompts
            .Where(p => p.UserId == userId && p.CreatedAt < ttlStart
                        && (p.Status == PromptStatus.Pending || p.Status == PromptStatus.Dismissed))
            .ToListAsync(ct);
        foreach (var p in stale)
        {
            p.Status = PromptStatus.Expired;
        }

        if (!await TrySaveAsync(ct))
        {
            // Паралельний GET уже створив ці prompt'и: нічого не втрачено
            db.ChangeTracker.Clear();
        }
    }

    // ---------------------------------------------------------------- POST shown

    /// <summary>Фронтенд справді показав prompt. Ідемпотентно в межах ReshowWindow.</summary>
    public async Task<PromptResult<ShownAck>> MarkShownAsync(Guid promptId, Guid userId, CancellationToken ct)
    {
        var settings = options.Value;
        var now = Now;

        var prompt = await db.FeedbackPrompts.FirstOrDefaultAsync(p => p.Id == promptId && p.UserId == userId, ct);
        if (prompt is null)
        {
            return PromptResult<ShownAck>.NotFound();
        }

        var schedule = await GetOrCreateScheduleAsync(prompt.UserId, ct);

        if (prompt.Status == PromptStatus.Shown && prompt.ShownAt > now - settings.ReshowWindow)
        {
            return PromptResult<ShownAck>.Ok(new ShownAck(prompt.Id, prompt.Status, prompt.AskedCount, schedule.NextAllowedAt));
        }

        if (prompt.Status is PromptStatus.Answered or PromptStatus.Expired)
        {
            return PromptResult<ShownAck>.Conflict($"Prompt is {prompt.Status} and cannot be shown.");
        }

        // Усе, що було показане раніше й лишилося без відповіді, вважається закритим (включно з цим prompt'ом)
        await ResolveStaleShownAsync(prompt.UserId, schedule, now, ct);

        var tooOld = prompt.CreatedAt < now - settings.PromptTtl;
        if (tooOld && prompt.Status != PromptStatus.Expired)
        {
            prompt.Status = PromptStatus.Expired;
        }

        if (prompt.Status == PromptStatus.Expired || prompt.AskedCount >= settings.MaxAsksPerPrompt)
        {
            prompt.Status = PromptStatus.Expired;
            await TrySaveAsync(ct);
            return PromptResult<ShownAck>.Conflict("Prompt is expired and cannot be shown.");
        }

        prompt.Status = PromptStatus.Shown;
        prompt.AskedCount++;
        prompt.ShownAt = now;
        schedule.NextAllowedAt = now + settings.IntervalFor(schedule.DismissStreak);

        if (!await TrySaveAsync(ct))
        {
            return PromptResult<ShownAck>.Conflict("The prompt was changed by a concurrent request; retry.");
        }

        return PromptResult<ShownAck>.Ok(new ShownAck(prompt.Id, prompt.Status, prompt.AskedCount, schedule.NextAllowedAt));
    }

    private async Task ResolveStaleShownAsync(Guid userId, PromptSchedule schedule, DateTime now, CancellationToken ct)
    {
        var settings = options.Value;
        var staleBefore = now - settings.ReshowWindow;

        var stale = await db.FeedbackPrompts
            .Where(p => p.UserId == userId && p.Status == PromptStatus.Shown && p.ShownAt <= staleBefore)
            .ToListAsync(ct);

        foreach (var p in stale)
        {
            schedule.DismissStreak++;
            p.Status = CloseStatus(p, now);
        }
    }

    // ---------------------------------------------------------------- POST dismiss

    /// <summary>Користувач закрив поп-ап без відповіді. Графік не міняється: next_allowed_at виставлено при показі.</summary>
    public async Task<PromptResult<DismissAck>> DismissAsync(Guid promptId, Guid userId, CancellationToken ct)
    {
        var now = Now;
        var prompt = await db.FeedbackPrompts.FirstOrDefaultAsync(p => p.Id == promptId && p.UserId == userId, ct);
        if (prompt is null)
        {
            return PromptResult<DismissAck>.NotFound();
        }

        switch (prompt.Status)
        {
            case PromptStatus.Dismissed or PromptStatus.Expired:
                return PromptResult<DismissAck>.Ok(new DismissAck(prompt.Id, prompt.Status));
            case PromptStatus.Answered:
                return PromptResult<DismissAck>.Conflict("Prompt is already answered.");
            case PromptStatus.Pending:
                return PromptResult<DismissAck>.Conflict("Prompt has not been shown yet.");
        }

        var schedule = await GetOrCreateScheduleAsync(prompt.UserId, ct);
        schedule.DismissStreak++;
        prompt.Status = CloseStatus(prompt, now);

        if (!await TrySaveAsync(ct))
        {
            return PromptResult<DismissAck>.Conflict("The prompt was changed by a concurrent request; retry.");
        }

        return PromptResult<DismissAck>.Ok(new DismissAck(prompt.Id, prompt.Status));
    }

    /// <summary>Закритий без відповіді prompt: якщо покази вичерпано чи він протермінований, він Expired, інакше Dismissed.</summary>
    private PromptStatus CloseStatus(FeedbackPrompt prompt, DateTime now)
    {
        var settings = options.Value;
        return prompt.AskedCount >= settings.MaxAsksPerPrompt || prompt.CreatedAt < now - settings.PromptTtl
            ? PromptStatus.Expired
            : PromptStatus.Dismissed;
    }

    // ---------------------------------------------------------------- POST answer

    /// <summary>
    /// Відповідь: оцінка 1–5, теги лише для 1–3 і лише з активних кодів довідника. Повторна відповідь це Conflict (409).
    /// Статичні перевірки (діапазон оцінки, теги при оцінці > 3) робить ендпоінт, тут лише те, що потребує БД.
    /// </summary>
    public async Task<PromptResult<AnswerAck>> AnswerAsync(
        Guid promptId, Guid userId, int rating, IReadOnlyCollection<string> tags, CancellationToken ct)
    {
        var settings = options.Value;
        var now = Now;

        var prompt = await db.FeedbackPrompts.FirstOrDefaultAsync(p => p.Id == promptId && p.UserId == userId, ct);
        if (prompt is null)
        {
            return PromptResult<AnswerAck>.NotFound();
        }

        if (prompt.Status == PromptStatus.Answered)
        {
            return PromptResult<AnswerAck>.Conflict("Prompt is already answered.");
        }
        if (prompt.Status == PromptStatus.Expired)
        {
            return PromptResult<AnswerAck>.Conflict("Prompt is expired.");
        }

        var codes = tags.Distinct(StringComparer.Ordinal).ToList();
        if (codes.Count > 0)
        {
            var active = await db.FeedbackTags.AsNoTracking()
                .Where(t => t.IsActive && codes.Contains(t.Code))
                .Select(t => t.Code)
                .ToListAsync(ct);
            var unknown = codes.Except(active).ToList();
            if (unknown.Count > 0)
            {
                return PromptResult<AnswerAck>.Invalid([$"Unknown or inactive tag codes: {string.Join(", ", unknown)}."]);
            }
        }

        var response = new FeedbackResponse
        {
            Id = Guid.NewGuid(),
            PromptId = prompt.Id,
            UserId = prompt.UserId,
            Rating = rating,
            AnsweredAt = now,
            Tags = codes.Select(c => new FeedbackResponseTag { TagCode = c }).ToList(),
        };
        db.FeedbackResponses.Add(response);

        prompt.Status = PromptStatus.Answered;
        prompt.AnsweredAt = now;

        var schedule = await GetOrCreateScheduleAsync(prompt.UserId, ct);
        schedule.DismissStreak = 0;
        schedule.NextAllowedAt = now + settings.IntervalFor(0);

        if (!await TrySaveAsync(ct))
        {
            return PromptResult<AnswerAck>.Conflict("Prompt is already answered.");
        }

        return PromptResult<AnswerAck>.Ok(new AnswerAck(prompt.Id, response.Id, prompt.UserId));
    }

    // ---------------------------------------------------------------- helpers

    private async Task<PromptSchedule> GetOrCreateScheduleAsync(Guid userId, CancellationToken ct)
    {
        var schedule = await db.PromptSchedules.FirstOrDefaultAsync(s => s.UserId == userId, ct);
        if (schedule is null)
        {
            schedule = new PromptSchedule { UserId = userId };
            db.PromptSchedules.Add(schedule);
        }

        return schedule;
    }

    /// <summary>false, якщо паралельний запит встиг створити той самий рядок (унікальний індекс).</summary>
    private async Task<bool> TrySaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
    }

    private async Task<PromptView> ToViewAsync(FeedbackPrompt prompt, CancellationToken ct)
    {
        var shown = await db.TryEvents.AsNoTracking()
            .Where(e => e.Id == prompt.TryEventId)
            .Select(e => e.Shown)
            .FirstAsync(ct);

        var outfits = JsonSerializer.Deserialize<List<ShownOutfit>>(shown, Json) ?? [];
        var chosen = outfits.FirstOrDefault(o => o.OutfitKey == prompt.OutfitKey);

        return new PromptView(prompt.Id, prompt.CreatedAt, chosen?.Items ?? []);
    }
}
