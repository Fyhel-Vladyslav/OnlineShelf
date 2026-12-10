using FastEndpoints;
using UserService.src.UserService.Common;

namespace UserService.src.UserService.Host.Features.Email;

internal sealed record ConfirmEmailRequest(string? Token);

/// <summary>Підтвердження пошти за токеном із листа. Анонімно: користувач переходить за посиланням, де токена доступу може не бути.</summary>
internal sealed class ConfirmEmailEndpoint(IEmailConfirmationService confirmation) : Endpoint<ConfirmEmailRequest>
{
    public override void Configure()
    {
        Post(ApiRoutes.ConfirmEmail);
        AllowAnonymous();
    }

    public override async Task HandleAsync(ConfirmEmailRequest request, CancellationToken ct)
    {
        var result = await confirmation.ConfirmAsync(request.Token ?? "", ct);
        switch (result)
        {
            case ConfirmResult.Confirmed:
                await Send.OkAsync(cancellation: ct);
                break;
            case ConfirmResult.Expired:
                await Send.ResponseAsync(new { code = "token_expired", message = "Посилання застаріло. Надішліть лист повторно." }, 400, ct);
                break;
            default:
                await Send.ResponseAsync(new { code = "token_invalid", message = "Посилання недійсне або вже використане." }, 400, ct);
                break;
        }
    }
}
