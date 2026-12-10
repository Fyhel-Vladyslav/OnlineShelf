using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace OutfitOfferService.src.OutfitOfferService.Host.Services.PurchaseCheck;

/// <summary>
/// Ліміт запитів перевірки покупки: фіксоване вікно в одну хвилину на користувача (вбудований ASP.NET Core rate limiter).
/// Ключ береться з токена, а не із заголовка, як у Throttle FastEndpoints, тож клієнт не обійде ліміт. Запит це два проходи
/// Parse і дві генерації. Middleware працює до біндингу форми, тож відхилені запити не читають фото в пам'ять.
/// </summary>
public static class PurchaseCheckRateLimit
{
    public const string PolicyName = "purchase-check";

    public static RateLimitPartition<string> Partition(HttpContext context, PurchaseCheckOptions options) =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = options.ThrottlePerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });

    public static void Configure(RateLimiterOptions limiter, PurchaseCheckOptions options)
    {
        limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        limiter.AddPolicy(PolicyName, context => Partition(context, options));
        limiter.OnRejected = async (context, ct) =>
        {
            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            {
                context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
            }

            await context.HttpContext.Response.WriteAsync("Too many purchase checks, try again in a minute.", ct);
        };
    }
}
