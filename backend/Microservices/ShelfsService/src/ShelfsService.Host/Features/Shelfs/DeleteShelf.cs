using FastEndpoints;
using ShelfsService.Extentions;
using Microsoft.AspNetCore.Http.HttpResults;
using ShelfsService.src.ShelfsService.Common.DTOs;
using ShelfsService.src.ShelfsService.Common.Interfaces;
using ShelfsService.src.ShelfsService.Common;

namespace ShelfsService.src.ShelfsService.Host.Features.Shelfs;
internal sealed record DeleteShelfByIdRequest
{
    public Guid ShelfId { get; init; }
};

internal sealed class DeleteUser : Endpoint<DeleteShelfByIdRequest, Results<Ok<Guid>, NotFound>>
{
    private readonly IShelfsRepository _repos;
    private readonly IHostEnvironment _env;

    public DeleteUser(IShelfsRepository repos, IHostEnvironment env)
    {
        _repos = repos;
        _env = env;
    }

    public override void Configure()
    {
        Delete(ApiRoutes.DeleteShelf);
        // Потрібен токен; видаляти можна лише свою полицю (або адміну)
    }

    public override async Task<Results<Ok<Guid>, NotFound>> ExecuteAsync(DeleteShelfByIdRequest req, CancellationToken ct)
    {
        var shelf = await _repos.GetShelfByIdAsync(req.ShelfId, ct);
        if (shelf is null || !User.CanActFor(shelf.UserId))
        {
            return TypedResults.NotFound(); // чужу полицю не підтверджуємо
        }

        var id = await _repos.DeleteShelfByIdAsync(req.ShelfId, ct);
        if(id == Guid.Empty)
            return TypedResults.NotFound();
        return TypedResults.Ok(id);
    }
}
