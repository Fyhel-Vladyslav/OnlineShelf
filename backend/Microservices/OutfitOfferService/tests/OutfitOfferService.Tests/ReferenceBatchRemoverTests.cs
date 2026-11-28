using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OutfitOfferService.src.OutfitOfferService.Common.Interfaces;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Reference;
using OutfitOfferService.src.OutfitOfferService.Repository.EfCore;
using OutfitOfferService.src.OutfitOfferService.Repository.EfCore.Entities;

namespace OutfitOfferService.Tests;

/// <summary>Видалення партії еталонів: заборонене, поки в ній є прийняті образи; файли з ImageService прибираються.</summary>
public class ReferenceBatchRemoverTests
{
    private sealed class FakeImages(bool failOnDelete = false) : IReferenceImageStore
    {
        public List<(string Big, string Small)> Deleted { get; } = [];

        public Task<(string BigImage, string SmallImage)?> UploadAsync(byte[] imageBytes, string fileName, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<byte[]> DownloadOriginalAsync(string bigImage, CancellationToken ct) => throw new NotSupportedException();

        public Task DeleteAsync(string bigImage, string smallImage, CancellationToken ct)
        {
            if (failOnDelete)
            {
                throw new InvalidOperationException("ImageService is down");
            }
            Deleted.Add((bigImage, smallImage));
            return Task.CompletedTask;
        }
    }

    private static DataContext NewDb() =>
        new(new DbContextOptionsBuilder<DataContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    /// <summary>Партія з фото; statuses[i] це статус образу i-го фото (null означає фото без образу).</summary>
    private static async Task<Guid> SeedBatchAsync(DataContext db, params ReferenceOutfitStatus?[] statuses)
    {
        var batch = new ReferenceBatch { Id = Guid.NewGuid(), OwnerUserId = Guid.NewGuid(), Name = "Batch" };
        db.ReferenceBatches.Add(batch);
        for (var i = 0; i < statuses.Length; i++)
        {
            var photo = new ReferencePhoto
            {
                Id = Guid.NewGuid(), BatchId = batch.Id, ContentHash = Guid.NewGuid().ToString("N"),
                BigImage = $"{i}_big.webp", SmallImage = $"{i}_small.webp",
            };
            db.ReferencePhotos.Add(photo);
            if (statuses[i] is { } status)
            {
                db.ReferenceOutfits.Add(new ReferenceOutfit { Id = Guid.NewGuid(), PhotoId = photo.Id, Status = status });
            }
        }
        await db.SaveChangesAsync();
        return batch.Id;
    }

    private static ReferenceBatchRemover Remover(DataContext db, FakeImages images) =>
        new(db, images, NullLogger<ReferenceBatchRemover>.Instance);

    [Fact]
    public async Task Batch_without_approved_outfits_is_removed_together_with_its_files()
    {
        await using var db = NewDb();
        var id = await SeedBatchAsync(db, ReferenceOutfitStatus.Ready, ReferenceOutfitStatus.Rejected, null);
        var images = new FakeImages();

        var outcome = await Remover(db, images).RemoveAsync(id, CancellationToken.None);

        Assert.Equal(BatchRemovalOutcome.Removed, outcome);
        Assert.False(await db.ReferenceBatches.AnyAsync(b => b.Id == id));
        Assert.Equal(3, images.Deleted.Count);
        Assert.Contains(("0_big.webp", "0_small.webp"), images.Deleted);
    }

    [Fact]
    public async Task Batch_with_an_approved_outfit_is_kept_and_nothing_is_deleted()
    {
        await using var db = NewDb();
        var id = await SeedBatchAsync(db, ReferenceOutfitStatus.Rejected, ReferenceOutfitStatus.Approved);
        var images = new FakeImages();

        var outcome = await Remover(db, images).RemoveAsync(id, CancellationToken.None);

        Assert.Equal(BatchRemovalOutcome.HasApprovedOutfits, outcome);
        Assert.True(await db.ReferenceBatches.AnyAsync(b => b.Id == id));
        Assert.Equal(2, await db.ReferencePhotos.CountAsync());
        Assert.Empty(images.Deleted);
    }

    [Fact]
    public async Task Approved_outfit_in_another_batch_does_not_block_removal()
    {
        await using var db = NewDb();
        var other = await SeedBatchAsync(db, ReferenceOutfitStatus.Approved);
        var id = await SeedBatchAsync(db, ReferenceOutfitStatus.NeedsReview);

        var outcome = await Remover(db, new FakeImages()).RemoveAsync(id, CancellationToken.None);

        Assert.Equal(BatchRemovalOutcome.Removed, outcome);
        Assert.True(await db.ReferenceBatches.AnyAsync(b => b.Id == other));
    }

    [Fact]
    public async Task Unknown_batch_is_not_found()
    {
        await using var db = NewDb();

        var outcome = await Remover(db, new FakeImages()).RemoveAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(BatchRemovalOutcome.NotFound, outcome);
    }

    [Fact]
    public async Task Failing_file_cleanup_does_not_undo_the_removal()
    {
        await using var db = NewDb();
        var id = await SeedBatchAsync(db, ReferenceOutfitStatus.Ready);

        var outcome = await Remover(db, new FakeImages(failOnDelete: true)).RemoveAsync(id, CancellationToken.None);

        Assert.Equal(BatchRemovalOutcome.Removed, outcome);
        Assert.False(await db.ReferenceBatches.AnyAsync(b => b.Id == id));
    }
}
