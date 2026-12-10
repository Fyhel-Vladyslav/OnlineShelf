using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;

namespace OutfitOfferService.Tests;

public class ReferenceBonusTests
{
    private const string Model = "fashion-clip_yolo";

    private static readonly float[] E1 = [1, 0, 0];
    private static readonly float[] E2 = [0, 1, 0];

    private static CatalogItem RefItem(OutfitSlot slot, float[] embedding) => new(
        Guid.NewGuid(), slot, 0, 0, 0, 0, string.Empty, string.Empty, new PhotoBox(0, 0, 1, 1), Vectors.Normalize(embedding));

    private static CatalogOutfit Reference(string model, params CatalogItem[] items) => new(
        Guid.NewGuid(), Guid.NewGuid(), "ref.webp", 681, 1024, model, items);

    private static SlottedItem Slotted(OutfitSlot slot, float[] embedding, string model = Model) => new(
        new WardrobeItem { Id = Guid.NewGuid(), Name = slot.ToString(), VisualEmbedding = embedding, EmbeddingModel = model },
        slot);

    [Fact]
    public void Identical_item_in_same_slot_gives_similarity_one()
    {
        var reference = Reference(Model, RefItem(OutfitSlot.Top, E1));

        var similarity = ReferenceBonus.Similarity([Slotted(OutfitSlot.Top, [2, 0, 0])], [reference]);

        Assert.Equal(1, similarity, precision: 6);
    }

    [Fact]
    public void Item_in_another_slot_does_not_count()
    {
        var reference = Reference(Model, RefItem(OutfitSlot.Top, E1));

        var similarity = ReferenceBonus.Similarity([Slotted(OutfitSlot.Bottom, E1)], [reference]);

        Assert.Equal(0, similarity);
    }

    [Fact]
    public void Similarity_is_mean_over_reference_items()
    {
        // Два еталонні речі, у образі збігається лише одна: схожість = (1 + 0) / 2
        var reference = Reference(Model, RefItem(OutfitSlot.Top, E1), RefItem(OutfitSlot.Bottom, E2));

        var similarity = ReferenceBonus.Similarity([Slotted(OutfitSlot.Top, E1)], [reference]);

        Assert.Equal(0.5, similarity, precision: 6);
    }

    [Fact]
    public void Embeddings_of_another_model_are_not_compared()
    {
        var reference = Reference(Model, RefItem(OutfitSlot.Top, E1));

        var similarity = ReferenceBonus.Similarity([Slotted(OutfitSlot.Top, E1, model: "other-model")], [reference]);

        Assert.Equal(0, similarity);
    }

    [Fact]
    public void Similarity_takes_the_closest_reference()
    {
        var far = Reference(Model, RefItem(OutfitSlot.Top, E2));
        var near = Reference(Model, RefItem(OutfitSlot.Top, E1));

        var similarity = ReferenceBonus.Similarity([Slotted(OutfitSlot.Top, E1)], [far, near]);

        Assert.Equal(1, similarity, precision: 6);
    }

    [Fact]
    public void Batch_similarities_match_single_outfit_results()
    {
        var references = new[]
        {
            Reference(Model, RefItem(OutfitSlot.Top, E1), RefItem(OutfitSlot.Bottom, E2)),
            Reference(Model, RefItem(OutfitSlot.Top, E2)),
        };
        var outfits = new IReadOnlyList<SlottedItem>[]
        {
            [Slotted(OutfitSlot.Top, E1), Slotted(OutfitSlot.Bottom, E2)],
            [Slotted(OutfitSlot.Top, [0.6f, 0.8f, 0f])],
            [Slotted(OutfitSlot.Shoes, E1)],
            [],
        };

        var batch = ReferenceBonus.Similarities(outfits, references);

        for (var k = 0; k < outfits.Length; k++)
        {
            Assert.Equal(ReferenceBonus.Similarity(outfits[k], references), batch[k], precision: 6);
        }
        Assert.Equal(1, batch[0], precision: 6);
        Assert.Equal(0, batch[2]);
        Assert.Equal(0, batch[3]);
    }

    [Fact]
    public void Apply_scales_positive_score_and_keeps_non_positive_scores()
    {
        Assert.Equal(1.0 * (1 + 0.05 * 0.5), ReferenceBonus.Apply(1.0, 0.5, 0.05), precision: 9);
        Assert.Equal(-0.4, ReferenceBonus.Apply(-0.4, 1.0, 0.05), precision: 9);
        Assert.Equal(0.7, ReferenceBonus.Apply(0.7, 1.0, 0), precision: 9);
    }

    [Fact]
    public void Dot_matches_plain_loop_for_lengths_that_are_not_multiples_of_vector_width()
    {
        var random = new Random(7);
        var a = Enumerable.Range(0, 515).Select(_ => (float)random.NextDouble() - 0.5f).ToArray();
        var b = Enumerable.Range(0, 515).Select(_ => (float)random.NextDouble() - 0.5f).ToArray();

        var expected = 0f;
        for (var i = 0; i < a.Length; i++) expected += a[i] * b[i];

        Assert.Equal(expected, Vectors.Dot(a, b), precision: 3);
    }

    [Fact]
    public void Normalize_gives_unit_length_and_empty_for_zero_vector()
    {
        var normalized = Vectors.Normalize([3f, 4f]);

        Assert.Equal(1f, Vectors.Dot(normalized, normalized), precision: 5);
        Assert.Empty(Vectors.Normalize([0f, 0f]));
    }
}
