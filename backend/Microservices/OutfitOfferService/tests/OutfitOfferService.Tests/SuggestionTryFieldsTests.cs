using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;
using OutfitOfferService.src.OutfitOfferService.Host.Features.Suggestions;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;

namespace OutfitOfferService.Tests;

/// <summary>Поля «Спробую» у /offers/suggestions: ключ образу, id віртуальних речей, кольори й візерунок.</summary>
public class SuggestionTryFieldsTests
{
    private static GapSuggestion Suggestion(out WardrobeItem top, out CatalogItem missingBottom)
    {
        top = TestData.Item("Blue shirt", Types.Shirt) with { ColorMain = "blue", ColorSecond = "white", AttributePattern = 3 };
        var matchedRef = new CatalogItem(
            Guid.NewGuid(), OutfitSlot.Top, Types.Shirt, 0, 0, 0, "blue", "", new PhotoBox(0, 0, 1, 1), [1f]);
        missingBottom = new CatalogItem(
            Guid.NewGuid(), OutfitSlot.Bottom, Types.Pants, 0, 5, 0, "black", "", new PhotoBox(0, 0, 1, 1), [1f]);
        var reference = new CatalogOutfit(Guid.NewGuid(), Guid.NewGuid(), "ref.webp", 100, 200, "m", [matchedRef, missingBottom]);

        return new GapSuggestion(reference, [new MatchedItem(top, matchedRef, 0.95)], [missingBottom], 0.7);
    }

    [Fact]
    public void Response_exposes_reference_item_id_of_the_virtual_item_and_a_stable_key()
    {
        var suggestion = Suggestion(out var top, out var missing);

        var first = GetSuggestionsEndpoint.ToResponse(suggestion);
        var second = GetSuggestionsEndpoint.ToResponse(suggestion);

        Assert.Equal(missing.Id, first.Missing[0].ItemId);
        Assert.Equal(OutfitKey.Compute([top.Id, missing.Id]), first.OutfitKey);
        Assert.Equal(first.OutfitKey, second.OutfitKey);
    }

    [Fact]
    public void Response_carries_colors_and_pattern_for_matched_and_missing_items()
    {
        var suggestion = Suggestion(out _, out _);

        var response = GetSuggestionsEndpoint.ToResponse(suggestion);

        Assert.Equal(("blue", "white", 3), (response.Matched[0].ColorMain, response.Matched[0].ColorSecond, response.Matched[0].Pattern));
        Assert.Equal(("black", 5), (response.Missing[0].ColorMain, response.Missing[0].Pattern));
    }
}
