using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using PersonalizationService.src.PersonalizationService.Common;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;

namespace PersonalizationService.src.PersonalizationService.Host.Features.Tags;

public sealed record TagResponse(string Code, string Category, int SortOrder);

public sealed record GetTagsResponse(IReadOnlyList<TagResponse> Tags);

/// <summary>GET /personalization/tags: активні коди тегів відгуку. Тексти й переклад живуть на фронтенді.</summary>
public sealed class GetTagsEndpoint(DataContext db) : EndpointWithoutRequest<GetTagsResponse>
{
    public override void Configure()
    {
        Get(ApiRoutes.Tags);
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var tags = await db.FeedbackTags
            .AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.SortOrder)
            .Select(t => new TagResponse(t.Code, t.Category, t.SortOrder))
            .ToListAsync(ct);

        await Send.OkAsync(new GetTagsResponse(tags), ct);
    }
}
