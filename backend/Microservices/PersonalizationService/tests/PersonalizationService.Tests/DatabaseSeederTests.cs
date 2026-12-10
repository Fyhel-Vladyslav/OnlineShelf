using Microsoft.EntityFrameworkCore;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;

namespace PersonalizationService.Tests;

public class DatabaseSeederTests
{
    [Fact]
    public async Task Seeds_the_initial_tag_directory()
    {
        await using var db = TestData.NewDb();

        await DatabaseSeeder.SeedAsync(db);

        var tags = await db.FeedbackTags.OrderBy(t => t.SortOrder).ToListAsync();
        Assert.Equal(11, tags.Count);
        Assert.Equal("colors_clash", tags[0].Code);
        Assert.Equal("other", tags[^1].Code);
        Assert.All(tags, t => Assert.True(t.IsActive));
    }

    [Fact]
    public async Task Seeding_twice_is_idempotent_and_keeps_manual_changes()
    {
        await using var db = TestData.NewDb();
        await DatabaseSeeder.SeedAsync(db);
        var tag = await db.FeedbackTags.SingleAsync(t => t.Code == "uncomfortable");
        tag.IsActive = false;
        tag.SortOrder = 99;
        await db.SaveChangesAsync();

        await DatabaseSeeder.SeedAsync(db);

        Assert.Equal(11, await db.FeedbackTags.CountAsync());
        var after = await db.FeedbackTags.SingleAsync(t => t.Code == "uncomfortable");
        Assert.False(after.IsActive);
        Assert.Equal(99, after.SortOrder);
    }

    [Fact]
    public async Task Adds_only_missing_codes()
    {
        await using var db = TestData.NewDb();
        await DatabaseSeeder.SeedAsync(db);
        db.FeedbackTags.Remove(await db.FeedbackTags.SingleAsync(t => t.Code == "too_boring"));
        await db.SaveChangesAsync();

        await DatabaseSeeder.SeedAsync(db);

        Assert.Equal(11, await db.FeedbackTags.CountAsync());
    }
}
