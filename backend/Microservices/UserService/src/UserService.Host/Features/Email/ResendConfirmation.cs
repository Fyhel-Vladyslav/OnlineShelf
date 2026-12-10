using FastEndpoints;
using UserService.Extentions;
using UserService.src.UserService.Common;

namespace UserService.src.UserService.Host.Features.Email;

/// <summary>
/// Повторне надсилання листа підтвердження для користувача з токена (стан New). Не частіше ніж раз на хвилину.
/// Серед дій, доступних зі станом New, цей ендпоінт дозволено в BlockedUserMiddleware.
/// </summary>
internal sealed class ResendConfirmationEndpoint(IEmailConfirmationService confirmation) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Post(ApiRoutes.ResendConfirmation);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var result = await confirmation.ResendAsync(User.GetUserId(), ct);
        switch (result)
        {
            case ResendResult.Sent:
                await Send.OkAsync(cancellation: ct);
                break;
            case ResendResult.TooSoon:
                HttpContext.Response.Headers.RetryAfter = ((int)EmailConfirmationService.ResendInterval.TotalSeconds).ToString();
                await Send.ResponseAsync(new { code = "too_soon", message = "Лист уже надіслано. Спробуйте за хвилину." }, 429, ct);
                break;
            case ResendResult.SendFailed:
                await Send.ResponseAsync(new { code = "send_failed", message = "Не вдалося надіслати лист. Спробуйте пізніше." }, 502, ct);
                break;
            default:
                await Send.ResponseAsync(new { code = "not_applicable", message = "Пошту вже підтверджено." }, 409, ct);
                break;
        }
    }
}
