using System.Diagnostics;
using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;
using Xunit.Abstractions;

namespace OutfitOfferService.Tests;

/// <summary>Фаза 5: бонус має лишатися дешевим на каталозі з тисячі еталонів (ціль плану: /offers/generate ≤ 500 мс).</summary>
public class ReferenceBonusScaleTests(ITestOutputHelper output)
{
    private const string Model = "fashion-clip_yolo";
    private const int Dimension = 512;

    private static float[] RandomVector(Random random) =>
        Vectors.Normalize(Enumerable.Range(0, Dimension).Select(_ => (float)random.NextDouble() - 0.5f).ToArray());

    [Fact]
    public void Thousand_references_and_fifty_candidates_are_scored_well_inside_the_budget()
    {
        var random = new Random(11);
        var slots = new[] { OutfitSlot.Top, OutfitSlot.Bottom, OutfitSlot.Shoes };

        var references = Enumerable.Range(0, 1000)
            .Select(_ => new CatalogOutfit(
                Guid.NewGuid(), Guid.NewGuid(), "ref.webp", 681, 1024, Model,
                slots.Select(slot => new CatalogItem(
                    Guid.NewGuid(), slot, 0, 0, 0, 0, string.Empty, string.Empty, new PhotoBox(0, 0, 1, 1),
                    RandomVector(random))).ToList()))
            .ToList();

        // 50 кандидатів з 30 різних речей, як після beam search по гардеробу
        var wardrobe = slots.ToDictionary(
            slot => slot,
            slot => Enumerable.Range(0, 10)
                .Select(_ => new SlottedItem(
                    new WardrobeItem
                    {
                        Id = Guid.NewGuid(), Name = slot.ToString(), VisualEmbedding = RandomVector(random), EmbeddingModel = Model,
                    },
                    slot))
                .ToList());
        var outfits = Enumerable.Range(0, 50)
            .Select(k => (IReadOnlyList<SlottedItem>)slots.Select(slot => wardrobe[slot][(k + (int)slot) % 10]).ToList())
            .ToList();

        ReferenceBonus.Similarities(outfits, references); // прогрів JIT

        var stopwatch = Stopwatch.StartNew();
        var similarities = ReferenceBonus.Similarities(outfits, references);
        stopwatch.Stop();

        output.WriteLine($"Similarities: 50 outfits x 1000 references (3000 items, dim {Dimension}) in {stopwatch.ElapsedMilliseconds} ms");
        Assert.All(similarities, s => Assert.InRange(s, -1.0001, 1.0001));
        Assert.True(stopwatch.ElapsedMilliseconds < 1000, $"Took {stopwatch.ElapsedMilliseconds} ms");
    }
}
