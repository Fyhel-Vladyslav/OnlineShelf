using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using UserService.src.UserService.Common;
using UserService.src.UserService.Common.Interfaces;

namespace UserService.Extentions;

/// <summary>
/// Стан облікового запису за id. Токен самодостатній (див. PLAN_06), тому заблокований користувач із дійсним токеном
/// пройшов би перевірку підпису: стан треба питати в БД. Відповідь кешується на <see cref="Ttl"/>, щоб не ходити в БД
/// на кожен запит; зміна стану адміністратором скидає кеш одразу (<see cref="Invalidate"/>).
/// </summary>
public interface IUserStateReader
{
    /// <summary>Стан користувача або null, якщо такого немає. fresh = true читає з БД повз кеш.</summary>
    Task<int?> GetStateAsync(Guid userId, bool fresh = false, CancellationToken ct = default);

    void Invalidate(Guid userId);
}

public sealed class CachedUserStateReader(IMemoryCache cache, IServiceScopeFactory scopes) : IUserStateReader
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    private static string Key(Guid userId) => $"user-state:{userId}";

    public async Task<int?> GetStateAsync(Guid userId, bool fresh = false, CancellationToken ct = default)
    {
        if (!fresh && cache.TryGetValue(Key(userId), out int cached))
        {
            return cached;
        }

        using var scope = scopes.CreateScope();
        var repos = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var state = await repos.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => (int?)u.State)
            .FirstOrDefaultAsync(ct);

        // Відсутнього користувача не кешуємо: його можуть створити з тим самим id (сідер), а запис дешевий
        if (state is int value)
        {
            cache.Set(Key(userId), value, Ttl);
        }

        return state;
    }

    public void Invalidate(Guid userId) => cache.Remove(Key(userId));
}

public static class BlockedResponse
{
    /// <summary>403 з кодом email_not_confirmed: пошту не підтверджено, дія недоступна.</summary>
    public static async Task WriteEmailNotConfirmedAsync(HttpContext context, CancellationToken ct = default)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(AccountBlockedResponse.EmailNotConfirmed, ct);
    }

    /// <summary>403 з тілом {code: "user_blocked", message}. Клієнт за кодом відрізняє блокування від браку прав.</summary>
    public static async Task WriteAsync(HttpContext context, CancellationToken ct = default)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(AccountBlockedResponse.Blocked, ct);
    }
}

/// <summary>
/// Перевіряє стан автентифікованого користувача на кожному запиті до UserService. Заблокований отримує 403 user_blocked
/// ще до маршрутизації, тож жодна дія (включно зі зміною профілю) не виконується. Користувач зі станом New (пошту
/// не підтверджено) отримує 403 email_not_confirmed скрізь, крім RestrictedAllowedPaths. Запити без токена (вхід, реєстрація)
/// проходять далі: вхід і оновлення токена перевіряють стан самі.
/// </summary>
public sealed class BlockedUserMiddleware(RequestDelegate next)
{
    /// <summary>
    /// Єдині шляхи, доступні зі станом New: перевірка стану, повторний лист і оновлення токена (вхід і підтвердження
    /// анонімні й сюди не потрапляють). Усе інше дає 403 email_not_confirmed.
    /// </summary>
    public static readonly string[] RestrictedAllowedPaths =
    [
        "/" + ApiRoutes.MyStatus,
        "/" + ApiRoutes.ResendConfirmation,
        "/" + ApiRoutes.RefreshToken,
    ];

    public static bool IsAllowedWhenRestricted(PathString path) =>
        RestrictedAllowedPaths.Any(p => string.Equals(p, path.Value?.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));

    public async Task InvokeAsync(HttpContext context, IUserStateReader states)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var userId = context.User.GetUserId();
            if (userId != Guid.Empty)
            {
                var state = await states.GetStateAsync(userId, ct: context.RequestAborted);
                if (state is int value && value.IsBlocked())
                {
                    await BlockedResponse.WriteAsync(context, context.RequestAborted);
                    return;
                }

                if (state is int restricted && restricted.IsRestricted() && !IsAllowedWhenRestricted(context.Request.Path))
                {
                    await BlockedResponse.WriteEmailNotConfirmedAsync(context, context.RequestAborted);
                    return;
                }
            }
        }

        await next(context);
    }
}

public static class AccountStateExtensions
{
    public static IServiceCollection AddAccountStateGuard(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddSingleton<IUserStateReader, CachedUserStateReader>();
        return services;
    }

    /// <summary>Підключати одразу після UseAuthentication: потрібен заповнений HttpContext.User.</summary>
    public static IApplicationBuilder UseAccountStateGuard(this IApplicationBuilder app) =>
        app.UseMiddleware<BlockedUserMiddleware>();
}
