using FastEndpoints;
using PersonalizationService.Extentions;
using PersonalizationService.src.PersonalizationService.Common;
using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Host.Services;
using PersonalizationService.src.PersonalizationService.Host.Services.Profile;

namespace PersonalizationService.src.PersonalizationService.Host.Features.Try;

public sealed record RecordTryResponse(Guid EventId, bool Duplicate);

/// <summary>
/// POST /personalization/try: користувач натиснув «Спробую» під образом. Повторний клік по тій самій парі
/// generationId + chosenOutfitKey дає 200 з duplicate: true.
/// </summary>
public sealed class RecordTryEndpoint(TryEventService service, ProfileService profiles)
    : Endpoint<RecordTryRequest, RecordTryResponse>
{
    public override void Configure()
    {
        Post(ApiRoutes.Try); // потрібен токен
    }

    public override async Task HandleAsync(RecordTryRequest req, CancellationToken ct)
    {
        // userId береться з токена: клієнт може його й надсилати, але він мусить збігатися (адмін може інший)
        if (!User.TryResolveUserId(req.UserId, out var userId))
        {
            await Send.ForbiddenAsync(ct);
            return;
        }
        req = req with { UserId = userId };

        foreach (var error in TrySnapshotValidator.Validate(req))
        {
            AddError(error);
        }
        ThrowIfAnyErrors();

        var result = await service.RecordAsync(req, ct);
        await ProfileRefresh.TryAsync(profiles, req.UserId, Logger, ct);
        await Send.OkAsync(new RecordTryResponse(result.EventId, result.Duplicate), ct);
    }
}
