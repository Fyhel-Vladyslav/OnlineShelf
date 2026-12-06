using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

/// <summary>
/// Блокування користувача на вході в систему. Токен самодостатній, тому заблокований із дійсним токеном пройшов би перевірку
/// підпису й дістався б будь-якого сервісу. Gateway питає UserService про стан власника токена, кешує відповідь на
/// CacheSeconds і для заблокованого повертає 403 {code: "user_blocked"} ще до маршрутизації. Це єдине місце, де перевірка
/// діє для всіх сервісів за Gateway; сам UserService перевіряє стан у власному конвеєрі, а решта сервісів без Gateway
/// недоступна ззовні (порти опубліковано лише на 127.0.0.1).
/// </summary>
public sealed class AccountStateOptions
{
    public const string Section = "AccountState";

    /// <summary>Як довго Gateway пам'ятає стан користувача. Саме стільки блокування може діяти із запізненням.</summary>
    public int CacheSeconds { get; set; } = 30;
}

public interface IUserStatusClient
{
    /// <summary>true: заблокований; false: дозволений; null: стан невідомий (UserService недоступний або відповів несподівано).</summary>
    Task<bool?> IsBlockedAsync(string bearerToken, CancellationToken ct);
}

public sealed class UserStatusClient(HttpClient http, ILogger<UserStatusClient> log) : IUserStatusClient
{
    public const string BlockedCode = "user_blocked";

    public async Task<bool?> IsBlockedAsync(string bearerToken, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "users/me/status");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
            using var response = await http.SendAsync(request, ct);

            if (response.StatusCode == HttpStatusCode.OK)
            {
                return false;
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                // 403 буває й за браком прав, тому блокування визначаємо лише за кодом у тілі
                var body = await response.Content.ReadAsStringAsync(ct);
                return HasBlockedCode(body) ? true : null;
            }

            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning(ex, "UserService status check failed");
            return null;
        }
    }

    public static bool HasBlockedCode(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                   && doc.RootElement.TryGetProperty("code", out var code)
                   && code.GetString() == BlockedCode;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

public sealed class BlockedUserMiddleware(RequestDelegate next)
{
    private const string BlockedMessage =
        "Обліковий запис заблоковано. Ви не можете виконувати жодних дій, зверніться до адміністратора.";

    public async Task InvokeAsync(
        HttpContext context,
        IUserStatusClient client,
        IMemoryCache cache,
        Microsoft.Extensions.Options.IOptions<AccountStateOptions> options,
        ILogger<BlockedUserMiddleware> log)
    {
        // Запити без дійсного токена (вхід, реєстрація, публічні маршрути) не перевіряємо: вхід перевіряє стан сам
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var userId = context.User.FindFirstValue(JwtRegisteredClaimNames.NameId)
                         ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            var token = ExtractBearer(context.Request.Headers.Authorization);

            if (userId is not null && token is not null)
            {
                var key = $"blocked:{userId}";
                if (!cache.TryGetValue(key, out bool blocked))
                {
                    var status = await client.IsBlockedAsync(token, context.RequestAborted);
                    if (status is null)
                    {
                        // Відмовостійкість важливіша: якщо UserService не відповів, запит не блокуємо і нічого не кешуємо
                        log.LogWarning("User state of {UserId} is unknown, the request is let through", userId);
                        await next(context);
                        return;
                    }

                    blocked = status.Value;
                    cache.Set(key, blocked, TimeSpan.FromSeconds(Math.Max(1, options.Value.CacheSeconds)));
                }

                if (blocked)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsJsonAsync(
                        new { code = UserStatusClient.BlockedCode, message = BlockedMessage },
                        context.RequestAborted);
                    return;
                }
            }
        }

        await next(context);
    }

    private static string? ExtractBearer(string? header)
    {
        const string prefix = "Bearer ";
        return header is not null && header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? header[prefix.Length..].Trim()
            : null;
    }
}

public static class AccountStateExtension
{
    public static IServiceCollection AddGatewayAccountState(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AccountStateOptions>(configuration.GetSection(AccountStateOptions.Section));
        services.AddMemoryCache();
        services.AddHttpClient<IUserStatusClient, UserStatusClient>(client =>
        {
            client.BaseAddress = new Uri(configuration["UserService:BaseUrl"] ?? "http://userservice:8080/");
            client.Timeout = TimeSpan.FromSeconds(2);
        });
        return services;
    }

    /// <summary>Підключати після UseAuthentication і перед UseOcelot.</summary>
    public static IApplicationBuilder UseGatewayAccountState(this IApplicationBuilder app) =>
        app.UseMiddleware<BlockedUserMiddleware>();
}
