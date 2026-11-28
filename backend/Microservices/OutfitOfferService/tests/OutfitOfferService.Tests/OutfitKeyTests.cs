using OutfitOfferService.OutfitOfferService.Host.Features.GenerateOutfit;
using OutfitOfferService.src.OutfitOfferService.Common.Models;

namespace OutfitOfferService.Tests;

public class OutfitKeyTests
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid C = Guid.Parse("ffffffff-0000-0000-0000-000000000003");

    [Fact]
    public void Key_matches_the_reference_vector()
    {
        // sha256("…0001|…0002")[:16] у hex, пораховано незалежно (Python hashlib): контракт з PersonalizationService
        Assert.Equal("84f37d048012c21aab26eccffc59c9e7", OutfitKey.Compute([A, B]));
    }

    [Fact]
    public void Key_does_not_depend_on_item_order()
    {
        Assert.Equal(OutfitKey.Compute([A, B, C]), OutfitKey.Compute([C, A, B]));
        Assert.Equal(OutfitKey.Compute([A, B, C]), OutfitKey.Compute([B, C, A]));
    }

    [Fact]
    public void Different_item_sets_give_different_keys()
    {
        Assert.NotEqual(OutfitKey.Compute([A, B]), OutfitKey.Compute([A, C]));
        Assert.NotEqual(OutfitKey.Compute([A, B]), OutfitKey.Compute([A, B, C]));
    }

    [Fact]
    public void Key_is_32_lowercase_hex_chars()
    {
        var key = OutfitKey.Compute([A, B, C]);

        Assert.Equal(32, key.Length);
        Assert.Matches("^[0-9a-f]{32}$", key);
    }

    [Fact]
    public void Response_carries_key_colors_pattern_and_neutral_multiplier()
    {
        var top = TestData.Item("Blue shirt", Types.Shirt) with { ColorMain = "blue", ColorSecond = "white", AttributePattern = 3 };
        var bottom = TestData.Item("Black pants", Types.Pants) with { ColorMain = "black" };
        var outfit = new ScoredOutfit(
            [new SlottedItem(top, OutfitSlot.Top), new SlottedItem(bottom, OutfitSlot.Bottom)],
            new OutfitScore(0.8, 0.8, 1, new Dictionary<string, double>(), []));

        var response = GenerateOutfitEndpoint.ToResponse(outfit);

        Assert.Equal(OutfitKey.Compute([bottom.Id, top.Id]), response.OutfitKey);
        Assert.Equal(1.0, response.PersonalMultiplier);
        Assert.Equal(("blue", "white", 3), (response.Items[0].ColorMain, response.Items[0].ColorSecond, response.Items[0].Pattern));
        Assert.Equal(("black", "", 0), (response.Items[1].ColorMain, response.Items[1].ColorSecond, response.Items[1].Pattern));
    }
}
