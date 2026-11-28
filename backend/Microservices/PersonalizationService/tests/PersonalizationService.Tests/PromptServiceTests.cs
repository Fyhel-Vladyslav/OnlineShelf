using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Host.Features.Prompt;
using PersonalizationService.src.PersonalizationService.Host.Services;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;
using PersonalizationService.src.PersonalizationService.Repository.EfCore.Entities;

namespace PersonalizationService.Tests;

/// <summary>Годинник, яким керує тест.</summary>
internal sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>Правила поп-апу з розділу «Правила поп-апу» плану (з поправкою: GET не змінює стан, показ підтверджує POST shown).</summary>
public class PromptServiceTests
{
    private readonly TestClock _clock = new();
    private readonly DataContext _db = TestData.NewDb();
    private readonly Guid _user = Guid.NewGuid();

    private PromptService Prompts => new(_db, _clock, Options.Create(new PersonalizationOptions()));
    private TryEventService Tries => new(_db, _clock);

    public PromptServiceTests()
    {
        DatabaseSeeder.SeedAsync(_db).GetAwaiter().GetResult();
    }

    /// <summary>Подія «Спробую» у поточний момент годинника; повертає ключ вибраного образу.</summary>
    private async Task<string> TryOutfitAsync(RecordTryRequest? request = null)
    {
        request ??= TestData.Request(userId: _user);
        await Tries.RecordAsync(request, default);
        return request.ChosenOutfitKey;
    }

    private void Wait(TimeSpan by) => _clock.Advance(by);

    private static TimeSpan Hours(double h) => TimeSpan.FromHours(h);
    private static TimeSpan Days(double d) => TimeSpan.FromDays(d);

    private async Task<PromptView?> Get() => await Prompts.GetPromptAsync(_user, default);

    private async Task<PromptSchedule> Schedule() => await _db.PromptSchedules.AsNoTracking().SingleAsync(s => s.UserId == _user);

    private async Task<FeedbackPrompt> PromptRow(Guid id) => await _db.FeedbackPrompts.AsNoTracking().SingleAsync(p => p.Id == id);

    // ---- коли питати

    [Fact]
    public async Task No_prompt_without_try_events()
    {
        Assert.Null(await Get());
    }

    [Fact]
    public async Task Does_not_ask_sooner_than_the_minimum_delay_after_the_click()
    {
        await TryOutfitAsync();

        Wait(Hours(23));
        Assert.Null(await Get());

        Wait(Hours(2));
        Assert.NotNull(await Get());
    }

    [Fact]
    public async Task Prompt_carries_the_chosen_outfit_and_try_time()
    {
        var request = TestData.Request(chosenIndex: 2, userId: _user);
        await TryOutfitAsync(request);
        var tryAt = _clock.GetUtcNow().UtcDateTime;

        Wait(Hours(25));
        var prompt = await Get();

        Assert.NotNull(prompt);
        Assert.Equal(tryAt, prompt.TryAt);
        Assert.Equal(request.Outfits[2].Items.Select(i => i.ItemId), prompt.Items.Select(i => i.ItemId));
    }

    [Fact]
    public async Task Does_not_ask_about_tries_older_than_the_ttl()
    {
        await TryOutfitAsync();

        Wait(Days(15));

        Assert.Null(await Get());
    }

    [Fact]
    public async Task Other_users_tries_are_not_offered()
    {
        await TryOutfitAsync(TestData.Request(userId: Guid.NewGuid()));

        Wait(Days(2));

        Assert.Null(await Get());
    }

    [Fact]
    public async Task Newest_eligible_try_is_asked_first()
    {
        await TryOutfitAsync();
        Wait(Hours(2));
        var newer = TestData.Request(userId: _user);
        await TryOutfitAsync(newer);

        Wait(Days(2));
        var prompt = await Get();

        Assert.Equal(newer.Outfits[1].Items.Select(i => i.ItemId), prompt!.Items.Select(i => i.ItemId));
    }

    // ---- GET не змінює стан

    [Fact]
    public async Task Get_is_repeatable_and_does_not_mark_the_prompt_as_shown()
    {
        await TryOutfitAsync();
        Wait(Days(1.5));

        var first = await Get();
        var second = await Get();

        Assert.Equal(first!.PromptId, second!.PromptId);
        var row = await PromptRow(first.PromptId);
        Assert.Equal(PromptStatus.Pending, row.Status);
        Assert.Equal(0, row.AskedCount);
        Assert.Empty(_db.PromptSchedules);
    }

    [Fact]
    public async Task One_prompt_per_try_event_even_with_repeated_gets()
    {
        await TryOutfitAsync();
        Wait(Days(2));

        await Get();
        await Get();

        Assert.Equal(1, await _db.FeedbackPrompts.CountAsync());
    }

    // ---- показ і графік

    [Fact]
    public async Task Shown_sets_the_three_day_pause_and_counts_the_ask()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;
        var shownAt = _clock.GetUtcNow().UtcDateTime;

        var result = await Prompts.MarkShownAsync(prompt.PromptId, _user, default);

        Assert.Equal(PromptOutcome.Ok, result.Outcome);
        Assert.Equal(PromptStatus.Shown, result.Value!.Status);
        Assert.Equal(1, result.Value.AskedCount);
        Assert.Equal(shownAt + Days(3), result.Value.NextAllowedAt);
    }

    [Fact]
    public async Task Repeated_get_within_the_reshow_window_returns_the_same_prompt()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;
        await Prompts.MarkShownAsync(prompt.PromptId, _user, default);

        Wait(TimeSpan.FromMinutes(20));
        var again = await Get();

        Assert.Equal(prompt.PromptId, again!.PromptId);
    }

    [Fact]
    public async Task Shown_is_idempotent_within_the_reshow_window()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;
        await Prompts.MarkShownAsync(prompt.PromptId, _user, default);

        Wait(TimeSpan.FromMinutes(10));
        var second = await Prompts.MarkShownAsync(prompt.PromptId, _user, default);

        Assert.Equal(1, second.Value!.AskedCount);
        Assert.Equal(0, (await Schedule()).DismissStreak);
    }

    [Fact]
    public async Task No_prompt_during_the_pause_after_a_show()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;
        await Prompts.MarkShownAsync(prompt.PromptId, _user, default);
        Wait(Hours(2));
        await TryOutfitAsync();
        Wait(Days(1.5));

        Assert.Null(await Get());

        Wait(Days(1.6));
        Assert.NotNull(await Get());
    }

    // ---- закриття

    [Fact]
    public async Task Explicit_dismiss_raises_the_streak_but_keeps_the_pause()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;
        var shown = await Prompts.MarkShownAsync(prompt.PromptId, _user, default);

        var dismissed = await Prompts.DismissAsync(prompt.PromptId, _user, default);

        Assert.Equal(PromptStatus.Dismissed, dismissed.Value!.Status);
        var schedule = await Schedule();
        Assert.Equal(1, schedule.DismissStreak);
        Assert.Equal(shown.Value!.NextAllowedAt, schedule.NextAllowedAt);
    }

    [Fact]
    public async Task Dismissed_prompt_is_asked_again_after_the_pause_and_the_next_pause_is_seven_days()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;
        await Prompts.MarkShownAsync(prompt.PromptId, _user, default);
        await Prompts.DismissAsync(prompt.PromptId, _user, default);

        Wait(Days(3.1));
        var again = await Get();
        var shownAt = _clock.GetUtcNow().UtcDateTime;
        var second = await Prompts.MarkShownAsync(again!.PromptId, _user, default);

        Assert.Equal(prompt.PromptId, again.PromptId);
        Assert.Equal(2, second.Value!.AskedCount);
        Assert.Equal(shownAt + Days(7), second.Value.NextAllowedAt);
    }

    [Fact]
    public async Task Prompt_expires_after_the_maximum_number_of_asks_without_an_answer()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;
        await Prompts.MarkShownAsync(prompt.PromptId, _user, default);
        await Prompts.DismissAsync(prompt.PromptId, _user, default);
        Wait(Days(3.1));
        await Prompts.MarkShownAsync(prompt.PromptId, _user, default);

        var dismissed = await Prompts.DismissAsync(prompt.PromptId, _user, default);

        Assert.Equal(PromptStatus.Expired, dismissed.Value!.Status);
        Wait(Days(8));
        Assert.Null(await Get());
    }

    [Fact]
    public async Task Ignored_prompt_counts_as_dismissed_when_the_next_one_is_shown()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var first = (await Get())!;
        await Prompts.MarkShownAsync(first.PromptId, _user, default);   // streak 0, пауза 3 дні, користувач ігнорує
        Wait(Hours(2));
        await TryOutfitAsync();
        Wait(Days(3.5));

        var next = (await Get())!;
        var shownAt = _clock.GetUtcNow().UtcDateTime;
        var shown = await Prompts.MarkShownAsync(next.PromptId, _user, default);

        Assert.NotNull(shown.Value);
        Assert.Equal(PromptStatus.Dismissed, (await PromptRow(first.PromptId)).Status);
        Assert.Equal(1, (await Schedule()).DismissStreak);
        Assert.Equal(shownAt + Days(7), shown.Value.NextAllowedAt);
    }

    [Fact]
    public async Task Pause_grows_to_fourteen_days_and_stays_there()
    {
        // Кожен новий prompt про окремий образ показуємо й ігноруємо
        var pauses = new List<TimeSpan>();
        for (var i = 0; i < 4; i++)
        {
            await TryOutfitAsync();
            Wait(Days(1.1));
            var prompt = (await Get())!;
            var shownAt = _clock.GetUtcNow().UtcDateTime;
            var shown = await Prompts.MarkShownAsync(prompt.PromptId, _user, default);
            pauses.Add(shown.Value!.NextAllowedAt!.Value - shownAt);
            Wait(pauses[^1] + Hours(1));
        }

        Assert.Equal([Days(3), Days(7), Days(14), Days(14)], pauses);
    }

    [Fact]
    public async Task Dismiss_of_a_prompt_that_was_never_shown_is_a_conflict()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;

        var result = await Prompts.DismissAsync(prompt.PromptId, _user, default);

        Assert.Equal(PromptOutcome.Conflict, result.Outcome);
    }

    // ---- відповідь

    [Fact]
    public async Task Answer_stores_rating_and_tags_resets_the_streak_and_starts_the_pause()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;
        await Prompts.MarkShownAsync(prompt.PromptId, _user, default);
        await Prompts.DismissAsync(prompt.PromptId, _user, default);    // streak 1
        Wait(Days(3.1));
        await Prompts.MarkShownAsync(prompt.PromptId, _user, default);
        var answeredAt = _clock.GetUtcNow().UtcDateTime;

        var result = await Prompts.AnswerAsync(prompt.PromptId, _user, 2, ["colors_clash", "too_boring"], default);

        Assert.Equal(PromptOutcome.Ok, result.Outcome);
        var response = await _db.FeedbackResponses.Include(r => r.Tags).SingleAsync();
        Assert.Equal(2, response.Rating);
        Assert.Equal(["colors_clash", "too_boring"], response.Tags.Select(t => t.TagCode).Order());
        Assert.Equal(PromptStatus.Answered, (await PromptRow(prompt.PromptId)).Status);
        var schedule = await Schedule();
        Assert.Equal(0, schedule.DismissStreak);
        Assert.Equal(answeredAt + Days(3), schedule.NextAllowedAt);
    }

    [Fact]
    public async Task Second_answer_to_the_same_prompt_is_a_conflict()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;
        await Prompts.AnswerAsync(prompt.PromptId, _user, 5, [], default);

        var second = await Prompts.AnswerAsync(prompt.PromptId, _user, 4, [], default);

        Assert.Equal(PromptOutcome.Conflict, second.Outcome);
        Assert.Equal(1, await _db.FeedbackResponses.CountAsync());
    }

    [Fact]
    public async Task Unknown_and_inactive_tag_codes_are_rejected()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;
        (await _db.FeedbackTags.SingleAsync(t => t.Code == "uncomfortable")).IsActive = false;
        await _db.SaveChangesAsync();

        var unknown = await Prompts.AnswerAsync(prompt.PromptId, _user, 1, ["no_such_tag"], default);
        var inactive = await Prompts.AnswerAsync(prompt.PromptId, _user, 1, ["uncomfortable"], default);

        Assert.Equal(PromptOutcome.Invalid, unknown.Outcome);
        Assert.Equal(PromptOutcome.Invalid, inactive.Outcome);
        Assert.Equal(PromptStatus.Pending, (await PromptRow(prompt.PromptId)).Status);
    }

    [Fact]
    public async Task Duplicate_tag_codes_are_stored_once()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;

        var result = await Prompts.AnswerAsync(prompt.PromptId, _user, 3, ["other", "other"], default);

        Assert.Equal(PromptOutcome.Ok, result.Outcome);
        Assert.Equal(1, await _db.FeedbackResponseTags.CountAsync());
    }

    [Fact]
    public async Task Answered_prompt_is_not_offered_again()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;
        await Prompts.AnswerAsync(prompt.PromptId, _user, 5, [], default);

        Wait(Days(4));

        Assert.Null(await Get());
    }

    [Fact]
    public async Task Unknown_prompt_id_is_not_found_for_every_action()
    {
        var id = Guid.NewGuid();

        Assert.Equal(PromptOutcome.NotFound, (await Prompts.MarkShownAsync(id, _user, default)).Outcome);
        Assert.Equal(PromptOutcome.NotFound, (await Prompts.DismissAsync(id, _user, default)).Outcome);
        Assert.Equal(PromptOutcome.NotFound, (await Prompts.AnswerAsync(id, _user, 5, [], default)).Outcome);
    }

    // ---- один prompt на образ у вікні TTL

    [Fact]
    public async Task Same_outfit_tried_twice_within_the_ttl_gets_one_prompt()
    {
        var request = TestData.Request(userId: _user);
        await TryOutfitAsync(request);
        Wait(Days(1));
        await TryOutfitAsync(request with { GenerationId = Guid.NewGuid() });

        Wait(Days(2));
        await Get();

        Assert.Equal(1, await _db.FeedbackPrompts.CountAsync());
    }

    [Fact]
    public async Task Same_outfit_tried_again_after_the_ttl_gets_a_new_prompt()
    {
        var request = TestData.Request(userId: _user);
        await TryOutfitAsync(request);
        Wait(Days(2));
        await Get();
        Wait(Days(15));
        await TryOutfitAsync(request with { GenerationId = Guid.NewGuid() });

        Wait(Days(2));
        await Get();

        Assert.Equal(2, await _db.FeedbackPrompts.CountAsync());
    }

    [Fact]
    public async Task Old_unshown_prompts_become_expired()
    {
        await TryOutfitAsync();
        Wait(Days(2));
        var prompt = (await Get())!;

        Wait(Days(15));
        await Get();

        Assert.Equal(PromptStatus.Expired, (await PromptRow(prompt.PromptId)).Status);
    }

    // ---- валідація відповіді (ендпоінт)

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(6, 0, false)]
    [InlineData(1, 2, true)]
    [InlineData(3, 1, true)]
    [InlineData(4, 1, false)]
    [InlineData(5, 0, true)]
    public void Answer_request_validation(int rating, int tagCount, bool valid)
    {
        var request = new AnswerPromptRequest
        {
            PromptId = Guid.NewGuid(),
            Rating = rating,
            Tags = Enumerable.Repeat("colors_clash", tagCount).ToList(),
        };

        Assert.Equal(valid, AnswerPromptEndpoint.Validate(request).Count == 0);
    }
}
