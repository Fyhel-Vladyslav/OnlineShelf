using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Host.Services;
using PersonalizationService.src.PersonalizationService.Host.Services.Profile;

namespace PersonalizationService.Tests;

public class ProfileMathTests
{
    private static readonly PersonalizationOptions Defaults = new();

    // ---- ключі ознак

    [Fact]
    public void Feature_keys_cover_item_both_colors_pattern_and_slot()
    {
        var item = TestData.Item("Top", "Blue", pattern: 3) with { ColorSecond = " White " };

        var keys = FeatureKeys.For(TestData.Outfit(1, item, TestData.Item("Bottom", "black")));

        Assert.Contains($"item:{item.ItemId:D}", keys);
        Assert.Contains("color:blue", keys);
        Assert.Contains("color:white", keys);
        Assert.Contains("color:black", keys);
        Assert.Contains("pattern:3", keys);
        Assert.Contains("slot:Top", keys);
        Assert.Contains("slot:Bottom", keys);
    }

    [Fact]
    public void Empty_second_color_gives_no_key_and_repeated_features_count_once()
    {
        var outfit = TestData.Outfit(1, TestData.Item("Top", "blue"), TestData.Item("Bottom", "blue"));

        var keys = FeatureKeys.For(outfit);

        Assert.DoesNotContain("color:", keys);
        Assert.Single(keys, k => k == "color:blue");
        Assert.Single(keys, k => k == "pattern:0");
    }

    [Fact]
    public void Virtual_item_gives_no_item_key_but_keeps_color_pattern_and_slot()
    {
        var virtualItem = TestData.Item("Bottom", "black", isVirtual: true, pattern: 2);

        var keys = FeatureKeys.For(TestData.Outfit(1, TestData.Item("Top"), virtualItem));

        Assert.DoesNotContain($"item:{virtualItem.ItemId:D}", keys);
        Assert.Contains("color:black", keys);
        Assert.Contains("pattern:2", keys);
        Assert.Contains("slot:Bottom", keys);
    }

    // ---- q_pos

    [Fact]
    public void Position_shares_sum_to_one_and_favor_upper_positions()
    {
        var outfits = Enumerable.Range(1, 6)
            .Select(p => TestData.Outfit(p, TestData.Item("Top"), TestData.Item("Bottom")))
            .ToList();

        var shares = ProfileMath.PositionShares(outfits, Defaults);

        Assert.Equal(1.0, shares.Sum(), 12);
        Assert.True(shares[0] > shares[1] && shares[1] > shares[2] && shares[2] > shares[3] && shares[3] > shares[4]);
        Assert.Equal(shares[4], shares[5], 12);   // далі четвертої позиції вага однакова (хвіст 0.3)
    }

    [Fact]
    public void Position_shares_of_two_outfits_follow_the_weights()
    {
        var outfits = new[]
        {
            TestData.Outfit(1, TestData.Item("Top"), TestData.Item("Bottom")),
            TestData.Outfit(2, TestData.Item("Top"), TestData.Item("Bottom")),
        };

        var shares = ProfileMath.PositionShares(outfits, Defaults);

        Assert.Equal(1.0 / 1.7, shares[0], 12);
        Assert.Equal(0.7 / 1.7, shares[1], 12);
    }

    // ---- розпад

    [Fact]
    public void Half_life_halves_counters_and_late_data_does_not_decay()
    {
        Assert.Equal(0.5, ProfileMath.Decay(TimeSpan.FromDays(60), 60), 12);
        Assert.Equal(0.25, ProfileMath.Decay(TimeSpan.FromDays(120), 60), 12);
        Assert.Equal(1.0, ProfileMath.Decay(TimeSpan.Zero, 60));
        Assert.Equal(1.0, ProfileMath.Decay(TimeSpan.FromDays(-3), 60));
    }

    // ---- множник

    [Fact]
    public void Cold_start_multiplier_is_exactly_one()
    {
        Assert.Equal(1.0, ProfileMath.Multiplier(0, 0, 0, 0, ProfileMath.NeutralRating, Defaults));
    }

    [Fact]
    public void Plan_example_blue_chosen_twice_with_expected_075_gives_about_1_15()
    {
        // lift = (2 + 3) / (0.75 + 3) = 1.333; m = exp(0.5 · ln 1.333) = 1.1547
        var multiplier = ProfileMath.Multiplier(2, 0.75, 0, 0, ProfileMath.NeutralRating, Defaults);

        Assert.Equal(Math.Sqrt(5 / 3.75), multiplier, 12);
        Assert.InRange(multiplier, 1.15, 1.16);
    }

    [Fact]
    public void Feature_shown_often_but_never_chosen_is_pushed_below_one()
    {
        Assert.True(ProfileMath.Multiplier(0, 2, 0, 0, 3, Defaults) < 1.0);
    }

    [Fact]
    public void Multiplier_is_clamped_to_the_configured_range()
    {
        Assert.Equal(Defaults.MaxMultiplier, ProfileMath.Multiplier(10_000, 0, 0, 0, 3, Defaults));
        Assert.Equal(Defaults.MinMultiplier, ProfileMath.Multiplier(0, 10_000, 0, 0, 3, Defaults));
    }

    // ---- оцінки

    [Fact]
    public void Smoothed_user_mean_is_three_without_ratings_and_approaches_the_real_mean()
    {
        Assert.Equal(3.0, ProfileMath.SmoothedMeanRating(0, 0, 3));
        Assert.Equal((50 + 9.0) / 13, ProfileMath.SmoothedMeanRating(50, 10, 3), 12);
    }

    [Fact]
    public void Generous_user_giving_fives_everywhere_gets_a_much_weaker_boost_than_without_centering()
    {
        var userMean = ProfileMath.SmoothedMeanRating(50, 10, 3);

        var centered = ProfileMath.RatingSignal(50, 10, userMean, 3);
        var uncentered = ProfileMath.RatingSignal(50, 10, ProfileMath.NeutralRating, 3);

        Assert.True(centered < uncentered / 2);
        Assert.True(centered > 0);
    }

    [Fact]
    public void Rating_below_the_users_own_mean_lowers_the_multiplier()
    {
        // П'ять двійок за ознакою користувача, який зазвичай ставить 4
        var multiplier = ProfileMath.Multiplier(0, 0, 10, 5, 4.0, Defaults);

        Assert.True(multiplier < 1.0);
    }

    [Fact]
    public void Rating_signal_stays_within_minus_one_and_one()
    {
        Assert.Equal(1.0, ProfileMath.RatingSignal(5_000, 1_000, 1.0, 3));
        Assert.Equal(-1.0, ProfileMath.RatingSignal(1_000, 1_000, 5.0, 0));
    }
}
