using FastEndpoints;
using Microsoft.AspNetCore.Http.HttpResults;
using ShelfsService.Extentions;
using ShelfsService.src.ShelfsService.Common;
using ShelfsService.src.ShelfsService.Common.Interfaces;

namespace ItemsService.src.ShelfsService.Host.Features.Items;
internal sealed record DeleteItemByIdRequest
{
    public Guid ItemId { get; init; }
};

internal sealed class DeleteUser : Endpoint<DeleteItemByIdRequest, Results<Ok<Guid>, NotFound>>
{
    private readonly IItemRepository _repos;
    private readonly IHostEnvironment _env;

    public DeleteUser(IItemRepository repos, IHostEnvironment env)
    {
        _repos = repos;
        _env = env;
    }

    public override void Configure()
    {
        Delete(ApiRoutes.DeleteItem);
        // Потрібен токен; видаляти можна лише свою річ (або адміну)
    }

    public override async Task<Results<Ok<Guid>, NotFound>> ExecuteAsync(DeleteItemByIdRequest req, CancellationToken ct)
    {
        var item = await _repos.GetItemByIdAsync(req.ItemId, ct);
        if (item is null || !User.CanActFor(item.UserId))
        {
            return TypedResults.NotFound(); // чужу річ не підтверджуємо
        }

        var id = await _repos.DeleteItemByIdAsync(req.ItemId, ct);
        if (id == Guid.Empty)
            return TypedResults.NotFound();
        return TypedResults.Ok(id);
    }
}
