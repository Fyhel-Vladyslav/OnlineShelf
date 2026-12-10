using Microsoft.EntityFrameworkCore;
using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;

namespace PersonalizationService.Tests;

internal static class TestData
{
    public static ShownItem Item(string slot, string color = "blue", bool isVirtual = false, int pattern = 0) => new()
    {
        ItemId = Guid.NewGuid(),
        Name = $"{slot} item",
        Slot = slot,
        ColorMain = color,
        Pattern = pattern,
        IsVirtual = isVirtual,
    };

    public static ShownOutfit Outfit(int position, params ShownItem[] items) => new()
    {
        OutfitKey = OutfitKey.Compute(items.Select(i => i.ItemId)),
        Position = position,
        FinalScore = 0.8 - position * 0.05,
        Items = [.. items],
    };

    public static RecordTryRequest SingleOutfitRequest(ShownOutfit outfit) => new()
    {
        UserId = Guid.NewGuid(),
        GenerationId = Guid.NewGuid(),
        ScorerVersion = "v1",
        ChosenOutfitKey = outfit.OutfitKey,
        Outfits = [outfit],
    };

    /// <summary>Знімок із трьох образів; за замовчуванням вибраний другий.</summary>
    public static RecordTryRequest Request(int chosenIndex = 1, Guid? userId = null, Guid? generationId = null)
    {
        var outfits = new[]
        {
            Outfit(1, Item("Top"), Item("Bottom"), Item("Shoes")),
            Outfit(2, Item("Top", "red"), Item("Bottom", "black"), Item("Shoes", "white")),
            Outfit(3, Item("FullBody", "green"), Item("Shoes")),
        };
        return new RecordTryRequest
        {
            UserId = userId ?? Guid.NewGuid(),
            GenerationId = generationId ?? Guid.NewGuid(),
            ScorerVersion = "v1",
            ChosenOutfitKey = outfits[chosenIndex].OutfitKey,
            Outfits = [.. outfits],
        };
    }

    public static DataContext NewDb() => new(
        new DbContextOptionsBuilder<DataContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
}
