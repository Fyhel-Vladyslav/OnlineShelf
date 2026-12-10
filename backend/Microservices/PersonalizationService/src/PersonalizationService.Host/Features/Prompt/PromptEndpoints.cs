using FastEndpoints;
using PersonalizationService.Extentions;
using PersonalizationService.src.PersonalizationService.Common;
using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Host.Services;
using PersonalizationService.src.PersonalizationService.Host.Services.Profile;

namespace PersonalizationService.src.PersonalizationService.Host.Features.Prompt;

public sealed class GetPromptRequest
{
    /// <summary>Необов'язковий: userId береться з токена; якщо тут інший id, дозволено лише адміністратору.</summary>
    public Guid UserId { get; set; }
}

public sealed record PromptOutfit(IReadOnlyList<ShownItem> Items);

public sealed record PromptResponse(Guid PromptId, PromptOutfit Outfit, DateTime TryAt);

/// <summary>
/// GET /personalization/prompt?userId=: чи показувати поп-ап. 200 з prompt'ом або 204. Стан не змінює:
/// показ підтверджується окремим POST .../shown.
/// </summary>
public sealed class GetPromptEndpoint(PromptService service) : Endpoint<GetPromptRequest, PromptResponse>
{
    public override void Configure()
    {
        Get(ApiRoutes.Prompt); // потрібен токен
    }

    public override async Task HandleAsync(GetPromptRequest req, CancellationToken ct)
    {
        if (!User.TryResolveUserId(req.UserId, out var userId))
        {
            await Send.ForbiddenAsync(ct);
            return;
        }

        var prompt = await service.GetPromptAsync(userId, ct);
        if (prompt is null)
        {
            await Send.NoContentAsync(ct);
            return;
        }

        await Send.OkAsync(new PromptResponse(prompt.PromptId, new PromptOutfit(prompt.Items), prompt.TryAt), ct);
    }
}

public sealed class PromptActionRequest
{
    public Guid PromptId { get; set; }
}

public sealed record PromptShownResponse(Guid PromptId, string Status, int AskedCount, DateTime? NextAllowedAt);

/// <summary>POST /personalization/prompt/{id}/shown: фронтенд показав поп-ап. Ідемпотентний у межах вікна повторного показу.</summary>
public sealed class PromptShownEndpoint(PromptService service) : PromptEndpoint<PromptActionRequest, PromptShownResponse>
{
    public override void Configure()
    {
        Post(ApiRoutes.PromptShown); // потрібен токен; prompt має належати користувачу з токена
    }

    public override async Task HandleAsync(PromptActionRequest req, CancellationToken ct)
    {
        var result = await service.MarkShownAsync(req.PromptId, User.GetUserId(), ct);
        if (await TrySendFailureAsync(result, ct))
        {
            return;
        }

        var ack = result.Value!;
        await Send.OkAsync(new PromptShownResponse(ack.PromptId, ack.Status.ToString(), ack.AskedCount, ack.NextAllowedAt), ct);
    }
}

public sealed record PromptDismissResponse(Guid PromptId, string Status);

/// <summary>POST /personalization/prompt/{id}/dismiss: користувач закрив поп-ап без відповіді.</summary>
public sealed class PromptDismissEndpoint(PromptService service) : PromptEndpoint<PromptActionRequest, PromptDismissResponse>
{
    public override void Configure()
    {
        Post(ApiRoutes.PromptDismiss);
    }

    public override async Task HandleAsync(PromptActionRequest req, CancellationToken ct)
    {
        var result = await service.DismissAsync(req.PromptId, User.GetUserId(), ct);
        if (await TrySendFailureAsync(result, ct))
        {
            return;
        }

        var ack = result.Value!;
        await Send.OkAsync(new PromptDismissResponse(ack.PromptId, ack.Status.ToString()), ct);
    }
}

public sealed class AnswerPromptRequest
{
    public Guid PromptId { get; set; }
    public int Rating { get; set; }
    public List<string> Tags { get; set; } = [];
}

public sealed record AnswerPromptResponse(Guid PromptId, Guid ResponseId);

/// <summary>
/// POST /personalization/prompt/{id}/answer: оцінка 1–5, теги (мультивибір) лише при оцінці 1–3 і лише з активних
/// кодів довідника. Повторна відповідь на той самий prompt дає 409.
/// </summary>
public sealed class AnswerPromptEndpoint(PromptService service, ProfileService profiles)
    : PromptEndpoint<AnswerPromptRequest, AnswerPromptResponse>
{
    public const int MaxRatingWithTags = 3;

    public override void Configure()
    {
        Post(ApiRoutes.PromptAnswer);
    }

    public override async Task HandleAsync(AnswerPromptRequest req, CancellationToken ct)
    {
        foreach (var error in Validate(req))
        {
            AddError(error);
        }
        ThrowIfAnyErrors();

        var result = await service.AnswerAsync(req.PromptId, User.GetUserId(), req.Rating, req.Tags, ct);
        if (await TrySendFailureAsync(result, ct))
        {
            return;
        }

        // Оцінка вже збережена; профіль достроюємо одразу, а збій тут не псує відповідь (GetProfile достроїть пізніше)
        await ProfileRefresh.TryAsync(profiles, result.Value!.UserId, Logger, ct);
        await Send.OkAsync(new AnswerPromptResponse(result.Value!.PromptId, result.Value.ResponseId), ct);
    }

    public static List<string> Validate(AnswerPromptRequest req)
    {
        var errors = new List<string>();
        if (req.Rating is < 1 or > 5)
        {
            errors.Add("Rating must be from 1 to 5.");
        }
        if (req.Tags.Count > 0 && req.Rating > MaxRatingWithTags)
        {
            errors.Add($"Tags are allowed only for ratings 1 to {MaxRatingWithTags}.");
        }
        if (req.Tags.Any(string.IsNullOrWhiteSpace))
        {
            errors.Add("Tags must not contain empty codes.");
        }

        return errors;
    }
}

/// <summary>Спільна відповідь на NotFound / Conflict / Invalid для дій над prompt'ом.</summary>
public abstract class PromptEndpoint<TReq, TRes> : Endpoint<TReq, TRes>
    where TReq : notnull
{
    /// <summary>true, якщо відповідь про помилку вже надіслано (результат не Ok).</summary>
    protected async Task<bool> TrySendFailureAsync<TValue>(PromptResult<TValue> result, CancellationToken ct)
    {
        switch (result.Outcome)
        {
            case PromptOutcome.Ok:
                return false;
            case PromptOutcome.NotFound:
                await Send.NotFoundAsync(ct);
                return true;
            case PromptOutcome.Conflict:
                await Send.StringAsync(result.Errors![0], StatusCodes.Status409Conflict, cancellation: ct);
                return true;
            default:
                foreach (var error in result.Errors!)
                {
                    AddError(error);
                }
                await Send.ErrorsAsync(cancellation: ct);
                return true;
        }
    }
}
