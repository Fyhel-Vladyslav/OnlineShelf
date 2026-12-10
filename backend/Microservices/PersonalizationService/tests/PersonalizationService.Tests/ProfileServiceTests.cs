using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Host.Services;
using PersonalizationService.src.PersonalizationService.Host.Services.Profile;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;

namespace PersonalizationService.Tests;

public class ProfileServiceTests
{
    private readonly TestClock _clock = new();
    private readonly DataContext _db = TestData.NewDb();
    private readonly Guid _user = Guid.NewGuid();
    private readonly IOptions<PersonalizationOptions> _options = Options.Create(new PersonalizationOptions());

    private ProfileService Profiles => new(_db, _clock, _options);
    private TryEventService Tries => new(_db, _clock);
    private PromptService Prompts => new(_db, _clock, _options);

    public ProfileServiceTests()
    {
        DatabaseSeeder.SeedAsync(_db).GetAwaiter().GetResult();
    }

    private static double Near(double value) => Math.Round(value, 9);

    /// <summary>
    /// Набір із трьох образів (позиції 1–3): [Top, Bottom, Shoes] blue / red, black, white / FullBody green + Shoes blue.
    /// Вибраний за замовчуванням другий.
    /// </summary>
    private async Task<RecordTryRequest> TryAsync(int chosenIndex = 1)
    {
        var request = TestData.Request(chosenIndex, _user);
        await Tries.RecordAsync(request, default);
        return request;
    }

    /// <summary>Відповідь про останній «Спробую»; час до неї (≥ MinDelayAfterTry) тест задає сам, щоб читання профілю були в один момент.</summary>
    private async Task AnswerAboutLatestTryAsync(int rating)
    {
        var prompt = await Prompts.GetPromptAsync(_user, default);
        Assert.NotNull(prompt);
        var result = await Prompts.AnswerAsync(prompt.PromptId, _user, rating, [], default);
        Assert.Equal(PromptOutcome.Ok, result.Outcome);
    }

    // ---------------------------------------------------------------- холодний старт

    [Fact]
    public async Task User_without_events_has_an_empty_profile()
    {
        var profile = await Profiles.GetProfileAsync(_user, default);

        Assert.Empty(profile.Multipliers);
        Assert.Equal(0, profile.TryEventsCount);
    }

    // ---------------------------------------------------------------- вибір і поправка на позицію

    [Fact]
    public async Task First_try_boosts_chosen_features_and_lowers_the_ones_only_in_other_outfits()
    {
        await TryAsync(chosenIndex: 1);

        var profile = await Profiles.GetProfileAsync(_user, default);

        // Позиції 1–3 з вагами 1.0, 0.7, 0.5: q = [1.0, 0.7, 0.5] / 2.2
        const double q2 = 0.7 / 2.2;
        Assert.Equal(Near(Math.Sqrt(4.0 / (q2 + 3))), Near(profile.Multipliers["color:red"]));
        const double q13 = (1.0 + 0.5) / 2.2;
        Assert.Equal(Near(Math.Sqrt(3.0 / (q13 + 3))), Near(profile.Multipliers["color:blue"]));
        Assert.True(profile.Multipliers["color:blue"] < 1.0);
        Assert.True(profile.Multipliers["color:red"] > 1.0);
        Assert.Equal(1, profile.TryEventsCount);
    }

    [Fact]
    public async Task Feature_present_in_every_shown_outfit_stays_neutral()
    {
        await TryAsync();

        var profile = await Profiles.GetProfileAsync(_user, default);

        // pattern:0 є в усіх трьох образах: вибір = очікування = 1, lift = 1 і ключа немає
        Assert.DoesNotContain("pattern:0", profile.Multipliers.Keys);
        // slot:Shoes теж в усіх трьох
        Assert.DoesNotContain("slot:Shoes", profile.Multipliers.Keys);
    }

    [Fact]
    public async Task Choosing_the_top_position_boosts_less_than_choosing_a_lower_one()
    {
        // Той самий набір: вибір 1-ї позиції очікуваний, вибір 3-ї дивує
        var top = await TryAsync(chosenIndex: 0);
        var topChosenColor = (await Profiles.GetProfileAsync(_user, default)).Multipliers[$"item:{top.Outfits[0].Items[0].ItemId:D}"];

        var other = Guid.NewGuid();
        var lowRequest = TestData.Request(chosenIndex: 2, userId: other);
        await Tries.RecordAsync(lowRequest, default);
        var lowChosen = (await new ProfileService(_db, _clock, _options).GetProfileAsync(other, default))
            .Multipliers[$"item:{lowRequest.Outfits[2].Items[0].ItemId:D}"];

        Assert.True(topChosenColor > 1.0);
        Assert.True(lowChosen > 1.0);
        // Вибрати очікувано першу дає меншу несподіванку (e більше), ніж третю: lift третьої вищий
        Assert.True(lowChosen > topChosenColor);
    }

    [Fact]
    public async Task Virtual_items_contribute_features_but_no_item_key()
    {
        var virtualItem = TestData.Item("Bottom", "black", isVirtual: true);
        var real = TestData.Item("Top", "red");
        var chosen = TestData.Outfit(1, real, virtualItem);
        var other = TestData.Outfit(2, TestData.Item("Top", "blue"), TestData.Item("Bottom", "grey"));
        await Tries.RecordAsync(new RecordTryRequest
        {
            UserId = _user, GenerationId = Guid.NewGuid(), ScorerVersion = "v1",
            ChosenOutfitKey = chosen.OutfitKey, Outfits = [chosen, other],
        }, default);

        var profile = await Profiles.GetProfileAsync(_user, default);

        Assert.DoesNotContain($"item:{virtualItem.ItemId:D}", profile.Multipliers.Keys);
        Assert.Contains($"item:{real.ItemId:D}", profile.Multipliers.Keys);
        Assert.True(profile.Multipliers["color:black"] > 1.0);
    }

    // ---------------------------------------------------------------- ідемпотентність і перебудова

    [Fact]
    public async Task Reading_twice_does_not_count_events_twice()
    {
        await TryAsync();

        var first = await Profiles.GetProfileAsync(_user, default);
        var second = await Profiles.GetProfileAsync(_user, default);

        Assert.Equal(first.Multipliers, second.Multipliers);
        Assert.Equal(1, second.TryEventsCount);
        Assert.All(await _db.TryEvents.ToListAsync(), e => Assert.True(e.ProfileApplied));
    }

    [Fact]
    public async Task Refresh_applies_new_events_at_once_and_a_later_read_does_not_count_them_again()
    {
        await TryAsync();

        await Profiles.RefreshAsync(_user, default);
        Assert.All(await _db.TryEvents.ToListAsync(), e => Assert.True(e.ProfileApplied));
        var read = await Profiles.GetProfileAsync(_user, default);

        Assert.Equal(1, read.TryEventsCount);
        Assert.Equal(1.0, (await _db.UserProfiles.SingleAsync()).TryEventsCount);
    }

    [Fact]
    public async Task Events_stored_before_the_profile_existed_are_picked_up_on_first_read()
    {
        await TryAsync();
        _clock.Advance(TimeSpan.FromHours(1));
        await TryAsync();
        Assert.Empty(_db.ProfileFeatures);

        var profile = await Profiles.GetProfileAsync(_user, default);

        Assert.Equal(2, profile.TryEventsCount);
        Assert.NotEmpty(_db.ProfileFeatures);
    }

    [Fact]
    public async Task Profile_can_be_rebuilt_by_clearing_counters_and_flags()
    {
        await TryAsync(1);
        _clock.Advance(TimeSpan.FromDays(1));
        await TryAsync(2);
        _clock.Advance(TimeSpan.FromDays(2));
        await AnswerAboutLatestTryAsync(2);
        var before = await Profiles.GetProfileAsync(_user, default);

        _db.ProfileFeatures.RemoveRange(_db.ProfileFeatures);
        _db.UserProfiles.RemoveRange(_db.UserProfiles);
        foreach (var e in _db.TryEvents) e.ProfileApplied = false;
        foreach (var r in _db.FeedbackResponses) r.ProfileApplied = false;
        await _db.SaveChangesAsync();
        var after = await Profiles.GetProfileAsync(_user, default);

        Assert.Equal(before.TryEventsCount, after.TryEventsCount);
        Assert.Equal(before.Multipliers.Keys.Order(), after.Multipliers.Keys.Order());
        foreach (var (key, value) in before.Multipliers)
        {
            Assert.Equal(Near(value), Near(after.Multipliers[key]));
        }
    }

    [Fact]
    public async Task Profiles_of_different_users_are_independent()
    {
        await TryAsync();
        var other = Guid.NewGuid();

        var profile = await Profiles.GetProfileAsync(other, default);

        Assert.Empty(profile.Multipliers);
        Assert.Equal(0, profile.TryEventsCount);
    }

    // ---------------------------------------------------------------- межі і розпад

    [Fact]
    public async Task Repeating_the_same_choice_never_exceeds_the_configured_bounds()
    {
        for (var i = 0; i < 25; i++)
        {
            await TryAsync(chosenIndex: 1);
            _clock.Advance(TimeSpan.FromMinutes(5));
        }

        var profile = await Profiles.GetProfileAsync(_user, default);

        Assert.All(profile.Multipliers.Values, m => Assert.InRange(m, 0.7, 1.3));
        Assert.Equal(1.3, profile.Multipliers["color:red"]);
        Assert.Equal(0.7, profile.Multipliers["color:green"]);
    }

    [Fact]
    public async Task Multipliers_move_back_toward_one_with_the_half_life()
    {
        await TryAsync(chosenIndex: 1);
        var fresh = (await Profiles.GetProfileAsync(_user, default)).Multipliers["color:red"];

        _clock.Advance(TimeSpan.FromDays(60));
        var aged = (await Profiles.GetProfileAsync(_user, default)).Multipliers["color:red"];

        const double q2 = 0.7 / 2.2;
        Assert.Equal(Near(Math.Sqrt((0.5 + 3) / (q2 / 2 + 3))), Near(aged));
        Assert.True(aged > 1.0 && aged < fresh);
    }

    [Fact]
    public async Task Everything_fades_to_neutral_after_a_long_time()
    {
        await TryAsync(chosenIndex: 1);

        _clock.Advance(TimeSpan.FromDays(1500));
        var profile = await Profiles.GetProfileAsync(_user, default);

        Assert.All(profile.Multipliers.Values, m => Assert.InRange(m, 0.999, 1.001));
    }

    // ---------------------------------------------------------------- оцінки

    [Fact]
    public async Task Low_rating_lowers_multipliers_of_the_rated_outfit_and_leaves_others_alone()
    {
        await TryAsync(chosenIndex: 1);
        _clock.Advance(TimeSpan.FromDays(2));
        var before = await Profiles.GetProfileAsync(_user, default);

        await AnswerAboutLatestTryAsync(rating: 1);
        var after = await Profiles.GetProfileAsync(_user, default);

        Assert.True(after.Multipliers["color:red"] < before.Multipliers["color:red"]);
        // color:blue не було в оціненому образі: оцінка його не чіпає
        Assert.Equal(Near(before.Multipliers["color:blue"]), Near(after.Multipliers["color:blue"]));
    }

    [Fact]
    public async Task High_rating_raises_multipliers_of_the_rated_outfit()
    {
        await TryAsync(chosenIndex: 1);
        _clock.Advance(TimeSpan.FromDays(2));
        var before = await Profiles.GetProfileAsync(_user, default);

        await AnswerAboutLatestTryAsync(rating: 5);
        var after = await Profiles.GetProfileAsync(_user, default);

        Assert.True(after.Multipliers["color:red"] > before.Multipliers["color:red"]);
    }

    [Fact]
    public async Task Answers_are_applied_once()
    {
        await TryAsync();
        _clock.Advance(TimeSpan.FromDays(2));
        await AnswerAboutLatestTryAsync(rating: 2);

        var first = await Profiles.GetProfileAsync(_user, default);
        var second = await Profiles.GetProfileAsync(_user, default);

        Assert.Equal(first.Multipliers, second.Multipliers);
        var profile = await _db.UserProfiles.SingleAsync();
        Assert.Equal(1, profile.RatingN, 9);
        Assert.Equal(2, profile.RatingSum, 9);
        Assert.All(await _db.FeedbackResponses.ToListAsync(), r => Assert.True(r.ProfileApplied));
    }
}
