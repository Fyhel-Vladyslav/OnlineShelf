using Microsoft.EntityFrameworkCore;
using OutfitOfferService.src.OutfitOfferService.Common.Interfaces;
using OutfitOfferService.src.OutfitOfferService.Common.Models.Reference;
using OutfitOfferService.src.OutfitOfferService.Repository.EfCore;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.Reference;

public enum BatchRemovalOutcome
{
    Removed,
    NotFound,
    /// <summary>У партії є прийняті образи: вони живлять поради, тож спершу їх треба відхилити або повернути на перегляд.</summary>
    HasApprovedOutfits
}

/// <summary>
/// Видаляє партію еталонних фото разом з фото, образами й речами (каскадом у БД) і прибирає файли з ImageService.
/// Партія з прийнятими образами не видаляється.
/// </summary>
public sealed class ReferenceBatchRemover(DataContext db, IReferenceImageStore images, ILogger<ReferenceBatchRemover> logger)
{
    public async Task<BatchRemovalOutcome> RemoveAsync(Guid batchId, CancellationToken ct)
    {
        var batch = await db.ReferenceBatches.FirstOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null)
        {
            return BatchRemovalOutcome.NotFound;
        }

        if (await db.ReferenceOutfits.AnyAsync(o => o.Status == ReferenceOutfitStatus.Approved && o.Photo.BatchId == batchId, ct))
        {
            return BatchRemovalOutcome.HasApprovedOutfits;
        }

        var files = await db.ReferencePhotos
            .Where(p => p.BatchId == batchId)
            .Select(p => new { p.BigImage, p.SmallImage })
            .ToListAsync(ct);

        // Дочірні рядки (фото, образи, речі) прибирає каскад БД, тож вантажити їх не потрібно
        db.ReferenceBatches.Remove(batch);
        await db.SaveChangesAsync(ct);

        // Файли прибираємо вже після БД і без токена запиту: збій чи розрив з'єднання не повинні лишати наполовину
        foreach (var file in files)
        {
            try
            {
                await images.DeleteAsync(file.BigImage, file.SmallImage, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not delete {BigImage} of removed batch {BatchId} from ImageService", file.BigImage, batchId);
            }
        }

        return BatchRemovalOutcome.Removed;
    }
}
