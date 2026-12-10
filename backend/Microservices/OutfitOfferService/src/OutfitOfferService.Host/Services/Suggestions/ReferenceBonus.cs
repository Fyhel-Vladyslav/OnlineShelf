using OutfitOfferService.src.OutfitOfferService.Common.Models;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;

/// <summary>
/// Бонус схожості з еталонами дизайнера (фаза 5 плану): Final × (1 + β × схожість). Бізнес-логіка, ONNX-модель
/// не змінюється. Схожість образу з еталоном: для кожної речі еталону беремо найбільшу косинусну схожість з річчю
/// образу того самого слота (або 0), усереднюємо по речах еталону. Образ оцінюємо за найближчим еталоном.
/// </summary>
public static class ReferenceBonus
{
    /// <summary>
    /// Схожість кожного образу з найближчим еталоном. Речі порівнюються з речами еталонів одна раз на запит
    /// (таблиця «річ × річ еталону»), тож вартість зростає з кількістю речей, а не з добутком образів на еталони.
    /// </summary>
    public static double[] Similarities(IReadOnlyList<IReadOnlyList<SlottedItem>> outfits, IReadOnlyList<CatalogOutfit> references)
    {
        var result = new double[outfits.Count];
        if (outfits.Count == 0 || references.Count == 0)
        {
            return result;
        }

        // Унікальні речі кандидатів з нормованими ембедингами; речі без ембедингу не беруть участі
        var itemIndex = new Dictionary<Guid, int>();
        var items = new List<(OutfitSlot Slot, string? Model, float[] Vector)>();
        var outfitItems = new int[outfits.Count][];
        for (var k = 0; k < outfits.Count; k++)
        {
            var indices = new List<int>();
            foreach (var slotted in outfits[k])
            {
                var vector = Vectors.Normalize(slotted.Item.VisualEmbedding);
                if (vector.Length == 0)
                {
                    continue;
                }

                if (!itemIndex.TryGetValue(slotted.Item.Id, out var index))
                {
                    index = items.Count;
                    itemIndex[slotted.Item.Id] = index;
                    items.Add((slotted.Slot, slotted.Item.EmbeddingModel, vector));
                }

                indices.Add(index);
            }

            outfitItems[k] = indices.ToArray();
        }

        // Плоский список речей еталонів; для кожного еталону запам'ятовуємо діапазон його речей
        var referenceItems = new List<(CatalogOutfit Reference, CatalogItem Item)>();
        var rangeStart = new int[references.Count];
        var rangeLength = new int[references.Count];
        for (var r = 0; r < references.Count; r++)
        {
            rangeStart[r] = referenceItems.Count;
            rangeLength[r] = references[r].Items.Count;
            referenceItems.AddRange(references[r].Items.Select(i => (references[r], i)));
        }

        var width = referenceItems.Count;
        var table = new float[items.Count * width];
        for (var i = 0; i < items.Count; i++)
        {
            var (slot, model, vector) = items[i];
            for (var j = 0; j < width; j++)
            {
                var (reference, referenceItem) = referenceItems[j];
                // Слот, модель і розмірність мають збігатися: ембединги різних моделей не порівнюються
                if (slot != referenceItem.Slot
                    || model != reference.EmbeddingModel
                    || vector.Length != referenceItem.Embedding.Length)
                {
                    continue;
                }

                // Еталонні ембединги нормовані при завантаженні в ReferenceCatalog, тож добуток = косинус
                table[i * width + j] = Vectors.Dot(vector, referenceItem.Embedding);
            }
        }

        for (var k = 0; k < outfits.Count; k++)
        {
            var indices = outfitItems[k];
            if (indices.Length == 0)
            {
                continue;
            }

            var best = 0.0;
            for (var r = 0; r < references.Count; r++)
            {
                if (rangeLength[r] == 0)
                {
                    continue;
                }

                var sum = 0.0;
                for (var j = rangeStart[r]; j < rangeStart[r] + rangeLength[r]; j++)
                {
                    var bestItem = 0f;
                    foreach (var i in indices)
                    {
                        var value = table[i * width + j];
                        if (value > bestItem)
                        {
                            bestItem = value;
                        }
                    }

                    sum += bestItem;
                }

                var referenceSimilarity = sum / rangeLength[r];
                if (referenceSimilarity > best)
                {
                    best = referenceSimilarity;
                }
            }

            result[k] = best;
        }

        return result;
    }

    public static double Similarity(IReadOnlyList<SlottedItem> outfit, IReadOnlyList<CatalogOutfit> references) =>
        Similarities([outfit], references)[0];

    /// <summary>Множник застосовуємо лише до додатного скору: для від'ємного збільшення означало б гіршу оцінку.</summary>
    public static double Apply(double finalScore, double similarity, double beta) =>
        finalScore > 0 && beta > 0 ? finalScore * (1 + beta * similarity) : finalScore;
}
