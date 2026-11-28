using FastEndpoints;
using OutfitOfferService.Extentions;
using OutfitOfferService.src.OutfitOfferService.Common;
using OutfitOfferService.src.OutfitOfferService.Repository.EfCore;
using OutfitOfferService.src.OutfitOfferService.Repository.EfCore.Entities;

namespace OutfitOfferService.src.OutfitOfferService.Host.Features.Reference;

public sealed record CreateReferenceBatchRequest
{
    /// <summary>Необов'язковий: власник партії це користувач з токена; якщо тут інший id, дозволено лише адміністратору.</summary>
    public Guid OwnerUserId { get; init; }
    public string Name { get; init; } = string.Empty;
}

public sealed record ReferenceBatchResponse(Guid Id, string Name, DateTime CreatedAt);

/// <summary>Нова партія еталонних фото: дизайнер створює її перед завантаженням кожної сесії.</summary>
public sealed class CreateReferenceBatchEndpoint(DataContext db, TimeProvider time)
    : Endpoint<CreateReferenceBatchRequest, ReferenceBatchResponse>
{
    public override void Configure()
    {
        Post(ApiRoutes.ReferenceBatches);
        Policies(JwtAuthorizationExtension.DesignerPolicy);
    }

    public override async Task HandleAsync(CreateReferenceBatchRequest req, CancellationToken ct)
    {
        if (!User.TryResolveUserId(req.OwnerUserId, out var ownerUserId))
        {
            await Send.ForbiddenAsync(ct);
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var name = string.IsNullOrWhiteSpace(req.Name) ? $"Batch {now:yyyy-MM-dd HH:mm}" : req.Name.Trim();
        var batch = new ReferenceBatch
        {
            Id = Guid.NewGuid(),
            OwnerUserId = ownerUserId,
            Name = name.Length <= 200 ? name : name[..200],
            CreatedAt = now,
        };
        db.ReferenceBatches.Add(batch);
        await db.SaveChangesAsync(ct);

        await Send.ResponseAsync(new ReferenceBatchResponse(batch.Id, batch.Name, batch.CreatedAt), StatusCodes.Status201Created, ct);
    }
}
