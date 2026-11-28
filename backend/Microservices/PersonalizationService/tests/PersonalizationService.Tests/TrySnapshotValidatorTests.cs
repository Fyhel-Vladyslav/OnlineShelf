using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Host.Services;

namespace PersonalizationService.Tests;

public class TrySnapshotValidatorTests
{
    [Fact]
    public void Valid_snapshot_has_no_errors()
    {
        Assert.Empty(TrySnapshotValidator.Validate(TestData.Request()));
    }

    [Fact]
    public void Chosen_outfit_must_be_in_the_shown_set()
    {
        var request = TestData.Request() with { ChosenOutfitKey = new string('a', 32) };

        Assert.Contains(TrySnapshotValidator.Validate(request), e => e.Contains("ChosenOutfitKey"));
    }

    [Fact]
    public void Outfit_key_must_match_item_ids()
    {
        var request = TestData.Request();
        var tampered = request.Outfits[0] with { OutfitKey = new string('b', 32) };
        request = request with { Outfits = [tampered, .. request.Outfits.Skip(1)] };

        Assert.Contains(TrySnapshotValidator.Validate(request), e => e.Contains("does not match the item ids"));
    }

    [Fact]
    public void Outfit_needs_at_least_two_items()
    {
        var request = TestData.SingleOutfitRequest(TestData.Outfit(1, TestData.Item("Top")));

        Assert.Contains(TrySnapshotValidator.Validate(request), e => e.Contains("from 2 to"));
    }

    [Fact]
    public void Shown_set_is_limited_to_twenty_outfits()
    {
        var outfits = Enumerable.Range(1, 21)
            .Select(p => TestData.Outfit(p, TestData.Item("Top"), TestData.Item("Bottom")))
            .ToList();
        var request = TestData.Request() with { Outfits = outfits, ChosenOutfitKey = outfits[0].OutfitKey };

        Assert.Contains(TrySnapshotValidator.Validate(request), e => e.Contains("from 1 to 20"));
    }

    [Fact]
    public void Positions_must_be_distinct()
    {
        var request = TestData.Request();
        var outfits = request.Outfits.Select(o => o with { Position = 1 }).ToList();

        Assert.Contains(TrySnapshotValidator.Validate(request with { Outfits = outfits }), e => e.Contains("distinct positions"));
    }

    [Fact]
    public void Unknown_slot_is_rejected()
    {
        var request = TestData.SingleOutfitRequest(TestData.Outfit(1, TestData.Item("Hat"), TestData.Item("Bottom")));

        Assert.Contains(TrySnapshotValidator.Validate(request), e => e.Contains("Slot must be one of"));
    }

    [Fact]
    public void Empty_user_generation_and_version_are_rejected()
    {
        var request = TestData.Request() with { UserId = Guid.Empty, GenerationId = Guid.Empty, ScorerVersion = " " };

        var errors = TrySnapshotValidator.Validate(request);

        Assert.Contains(errors, e => e.Contains("UserId"));
        Assert.Contains(errors, e => e.Contains("GenerationId"));
        Assert.Contains(errors, e => e.Contains("ScorerVersion"));
    }

    [Fact]
    public void Virtual_items_from_gap_suggestions_are_accepted()
    {
        var request = TestData.SingleOutfitRequest(
            TestData.Outfit(1, TestData.Item("Top"), TestData.Item("Bottom", isVirtual: true)));

        Assert.Empty(TrySnapshotValidator.Validate(request));
    }

    [Fact]
    public void Model_score_is_optional_but_must_be_finite_when_present()
    {
        var outfit = TestData.Outfit(1, TestData.Item("Top"), TestData.Item("Bottom"));

        Assert.Empty(TrySnapshotValidator.Validate(TestData.SingleOutfitRequest(outfit with { ModelScore = 0.77 })));
        Assert.Empty(TrySnapshotValidator.Validate(TestData.SingleOutfitRequest(outfit)));
        Assert.Contains(
            TrySnapshotValidator.Validate(TestData.SingleOutfitRequest(outfit with { ModelScore = double.NaN })),
            e => e.Contains("ModelScore"));
    }

    [Fact]
    public void Normalize_lowercases_colors_and_orders_by_position()
    {
        var request = TestData.Request();
        var shouting = request.Outfits[1] with
        {
            Items = request.Outfits[1].Items.Select(i => i with { ColorMain = " RED ", ColorSecond = "White" }).ToList(),
        };
        var shuffled = request with { Outfits = [request.Outfits[2], request.Outfits[0], shouting] };

        var normalized = TrySnapshotValidator.Normalize(shuffled);

        Assert.Equal([1, 2, 3], normalized.Outfits.Select(o => o.Position));
        Assert.All(normalized.Outfits[1].Items, i => Assert.Equal(("red", "white"), (i.ColorMain, i.ColorSecond)));
    }
}
