using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Host.Services;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;

namespace PersonalizationService.Tests;

public class TryEventServiceTests
{
    private static TryEventService Service(DataContext db) => new(db, TimeProvider.System);

    [Fact]
    public async Task First_click_creates_an_event_and_stores_the_whole_snapshot()
    {
        await using var db = TestData.NewDb();
        var request = TestData.Request(chosenIndex: 2);

        var result = await Service(db).RecordAsync(request, default);

        Assert.False(result.Duplicate);
        var stored = await db.TryEvents.SingleAsync();
        Assert.Equal(result.EventId, stored.Id);
        Assert.Equal(3, stored.ChosenPosition);
        Assert.Equal("v1", stored.ScorerVersion);
        var shown = JsonSerializer.Deserialize<List<ShownOutfit>>(stored.Shown, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(3, shown.Count);
        Assert.Equal(request.ChosenOutfitKey, shown[2].OutfitKey);
    }

    [Fact]
    public async Task Repeated_click_on_the_same_generation_and_outfit_is_a_duplicate()
    {
        await using var db = TestData.NewDb();
        var request = TestData.Request();
        var service = Service(db);

        var first = await service.RecordAsync(request, default);
        var second = await service.RecordAsync(request, default);

        Assert.False(first.Duplicate);
        Assert.True(second.Duplicate);
        Assert.Equal(first.EventId, second.EventId);
        Assert.Equal(1, await db.TryEvents.CountAsync());
    }

    [Fact]
    public async Task Another_outfit_of_the_same_generation_is_a_separate_event()
    {
        await using var db = TestData.NewDb();
        var first = TestData.Request(chosenIndex: 0);
        var second = first with { ChosenOutfitKey = first.Outfits[1].OutfitKey };
        var service = Service(db);

        await service.RecordAsync(first, default);
        var result = await service.RecordAsync(second, default);

        Assert.False(result.Duplicate);
        Assert.Equal(2, await db.TryEvents.CountAsync());
    }

    [Fact]
    public async Task Same_generation_id_from_another_user_is_not_a_duplicate()
    {
        await using var db = TestData.NewDb();
        var request = TestData.Request();
        var service = Service(db);

        await service.RecordAsync(request, default);
        var result = await service.RecordAsync(request with { UserId = Guid.NewGuid() }, default);

        Assert.False(result.Duplicate);
    }
}
