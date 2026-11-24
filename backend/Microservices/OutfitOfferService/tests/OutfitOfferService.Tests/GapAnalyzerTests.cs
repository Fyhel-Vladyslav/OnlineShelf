using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;

namespace OutfitOfferService.Tests;

public class GapAnalyzerTests
{
    // Типи 1, 2, 3 відповідають слотам Top, Bottom, Shoes. Ембединги — ортогональні одиничні вектори,
    // тож косинусна схожість однакових речей дорівнює 1, різних — 0.
    private const int TopType = 1, BottomType = 2, ShoesType = 3;
    private const string Model = "fashion-clip_yolo";

    private static readonly float[] E1 = [1, 0, 0];
    private static readonly float[] E2 = [0, 1, 0];
    private static readonly float[] E3 = [0, 0, 1];

    private static OutfitSlot SlotOf(int type) => type switch
    {
        TopType => OutfitSlot.Top,
        BottomType => OutfitSlot.Bottom,
        ShoesType => OutfitSlot.Shoes,
        _ => OutfitSlot.Unknown,
    };

    private static GapAnalysisOptions Options(int maxMissing = 2, int minMatched = 2) => new()
    {
        MatchThreshold = 0.8,
        MinMatchedItems = minMatched,
        MaxMissingItems = maxMissing,
    };

    private static CatalogItem RefItem(OutfitSlot slot, int type, float[] embedding) => new(
        Guid.NewGuid(), slot, type, 0, 0, 0, "Синій", "Сірий", new PhotoBox(0, 0, 10, 10), embedding);

    private static CatalogOutfit Reference(params CatalogItem[] items) => new(
        Guid.NewGuid(), Guid.NewGuid(), "ref.webp", 681, 1024, Model, items);

    private static WardrobeItem Wardrobe(int type, float[] embedding, string? model = Model) => new()
    {
        Id = Guid.NewGuid(),
        Name = $"type {type}",
        AttributeType = type,
        VisualEmbedding = embedding,
        EmbeddingModel = model,
    };

    private static CatalogOutfit TopBottomShoesReference() => Reference(
        RefItem(OutfitSlot.Top, TopType, E1),
        RefItem(OutfitSlot.Bottom, BottomType, E2),
        RefItem(OutfitSlot.Shoes, ShoesType, E3));

    [Fact]
    public void Finds_candidate_with_one_missing_item()
    {
        var wardrobe = new[] { Wardrobe(TopType, E1), Wardrobe(ShoesType, E3) };

        var candidates = GapAnalyzer.Find(wardrobe, [TopBottomShoesReference()], SlotOf, Options());

        var candidate = Assert.Single(candidates);
        Assert.Equal(2, candidate.Matched.Count);
        var missing = Assert.Single(candidate.Missing);
        Assert.Equal(OutfitSlot.Bottom, missing.Slot);
    }

    [Fact]
    public void Ignores_reference_when_too_few_items_match()
    {
        var wardrobe = new[] { Wardrobe(ShoesType, E3) };

        var candidates = GapAnalyzer.Find(wardrobe, [TopBottomShoesReference()], SlotOf, Options());

        Assert.Empty(candidates);
    }

    [Fact]
    public void Ignores_reference_when_too_many_items_are_missing()
    {
        var wardrobe = new[] { Wardrobe(TopType, E1), Wardrobe(BottomType, E2) };
        var reference = Reference(
            RefItem(OutfitSlot.Top, TopType, E1),
            RefItem(OutfitSlot.Bottom, BottomType, E2),
            RefItem(OutfitSlot.Shoes, ShoesType, E3),
            RefItem(OutfitSlot.Outerwear, 4, [0, 0, 1]));

        // Два збіги і два відсутні (взуття, верхній одяг) при ліміті MaxMissingItems = 1
        var candidates = GapAnalyzer.Find(wardrobe, [reference], SlotOf, Options(maxMissing: 1));

        Assert.Empty(candidates);
    }

    [Fact]
    public void Ignores_wardrobe_items_with_another_embedding_model()
    {
        var wardrobe = new[] { Wardrobe(TopType, E1, model: "other-model"), Wardrobe(ShoesType, E3) };

        var candidates = GapAnalyzer.Find(wardrobe, [TopBottomShoesReference()], SlotOf, Options());

        Assert.Empty(candidates);
    }

    [Fact]
    public void Ignores_items_without_embedding()
    {
        var wardrobe = new[] { Wardrobe(TopType, []), Wardrobe(ShoesType, E3) };

        var candidates = GapAnalyzer.Find(wardrobe, [TopBottomShoesReference()], SlotOf, Options());

        Assert.Empty(candidates);
    }

    [Fact]
    public void One_wardrobe_item_is_never_matched_to_two_reference_items()
    {
        // Одна біла сорочка з ембедингом E1 не може закрити і верх, і другий верх еталону
        var reference = Reference(
            RefItem(OutfitSlot.Top, TopType, E1),
            RefItem(OutfitSlot.Top, TopType, E1),
            RefItem(OutfitSlot.Shoes, ShoesType, E3));
        var wardrobe = new[] { Wardrobe(TopType, E1), Wardrobe(ShoesType, E3) };

        var candidate = Assert.Single(GapAnalyzer.Find(wardrobe, [reference], SlotOf, Options()));

        Assert.Equal(2, candidate.Matched.Count);
        Assert.Equal(2, candidate.Matched.Select(m => m.Item.Id).Distinct().Count());
        Assert.Single(candidate.Missing);
    }

    [Fact]
    public void Cosine_is_one_for_parallel_and_zero_for_orthogonal_or_empty_vectors()
    {
        Assert.Equal(1, GapAnalyzer.Cosine([1f, 2f, 3f], [2f, 4f, 6f]), precision: 6);
        Assert.Equal(0, GapAnalyzer.Cosine([1f, 0f], [0f, 1f]), precision: 6);
        Assert.Equal(0, GapAnalyzer.Cosine([], []));
        Assert.Equal(0, GapAnalyzer.Cosine([0f, 0f], [1f, 1f]));
    }
}
