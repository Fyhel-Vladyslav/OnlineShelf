using FastEndpoints;
using UserService.Extentions;
using UserService.src.UserService.Common;

namespace UserService.src.UserService.Host.Features.Users;

public sealed record MyStatusResponse(int State, string StateName);

/// <summary>
/// Стан облікового запису того, чий токен у запиті. Заблокований сюди не дійде: BlockedUserMiddleware поверне йому 403
/// user_blocked раніше. Цей ендпоінт викликає Gateway, щоб перевіряти блокування на кожному запиті до інших сервісів.
/// </summary>
internal sealed class GetMyStatus(IUserStateReader states) : EndpointWithoutRequest<MyStatusResponse>
{
    public override void Configure()
    {
        // Потрібен дійсний токен (як і скрізь, де не вказано AllowAnonymous)
        Get(ApiRoutes.MyStatus);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        // Читаємо повз кеш: Gateway кешує відповідь сам, а подвійний кеш подовжив би затримку блокування
        var state = await states.GetStateAsync(User.GetUserId(), fresh: true, ct);
        if (state is null)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        var name = Enum.IsDefined(typeof(UserState), state.Value) ? ((UserState)state.Value).ToString() : "Unknown";
        await Send.OkAsync(new MyStatusResponse(state.Value, name), ct);
    }
}
