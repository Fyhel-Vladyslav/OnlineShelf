using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using UserService.Extentions;
using UserService.src.UserService.Common;
using UserService.src.UserService.Common.Interfaces;
using UserService.src.UserService.Repository.EfCore.Entities;

namespace UserService.src.UserService.Host.Features.Email;

public enum ConfirmResult
{
    Confirmed,
    /// <summary>Токена немає, він уже використаний або належить користувачеві не зі стану New.</summary>
    Invalid,
    Expired,
}

public enum ResendResult
{
    Sent,
    /// <summary>Користувача немає або він не у стані New: нема що підтверджувати.</summary>
    NotApplicable,
    /// <summary>Попередній лист був надто недавно; RetryAfter каже, скільки чекати.</summary>
    TooSoon,
    /// <summary>Не вдалося надіслати лист (SMTP): токен збережено, користувач може спробувати знову.</summary>
    SendFailed,
}

public interface IEmailConfirmationService
{
    /// <summary>Видає новий токен (старий перестає діяти) і надсилає лист. Для нової реєстрації rateLimit не потрібен.</summary>
    Task<ResendResult> IssueAsync(User user, bool rateLimit, CancellationToken ct);

    Task<ResendResult> ResendAsync(Guid userId, CancellationToken ct);
    Task<ConfirmResult> ConfirmAsync(string token, CancellationToken ct);
}

public sealed class EmailConfirmationService(
    IUserRepository repos,
    IEmailSender sender,
    IUserStateReader states,
    IOptions<EmailOptions> options,
    ILogger<EmailConfirmationService> log,
    TimeProvider clock) : IEmailConfirmationService
{
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(24);
    public static readonly TimeSpan ResendInterval = TimeSpan.FromSeconds(60);

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public async Task<ResendResult> IssueAsync(User user, bool rateLimit, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (rateLimit && user.EmailVerifySentAt is { } sentAt && now - sentAt < ResendInterval)
        {
            return ResendResult.TooSoon;
        }

        // 32 випадкових байти: токен неможливо вгадати, у БД лежить лише його хеш
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        user.EmailVerifyTokenHash = Hash(token);
        user.EmailVerifyTokenExpiry = now + TokenLifetime;
        user.EmailVerifySentAt = now;
        await repos.UpdateUserAsync(user);

        try
        {
            var link = $"{options.Value.ConfirmUrlBase}?token={token}";
            await sender.SendAsync(user.Email, "Підтвердіть пошту в OnlineShelf", Body(user.Login, link), ct);
            return ResendResult.Sent;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Реєстрація не повинна падати через пошту: користувач попросить лист повторно
            log.LogError(ex, "Could not send the confirmation email to user {UserId}", user.Id);
            return ResendResult.SendFailed;
        }
    }

    public async Task<ResendResult> ResendAsync(Guid userId, CancellationToken ct)
    {
        var user = await repos.GetUserByIdAsync(userId, ct);
        if (user is null || !user.State.IsRestricted())
        {
            return ResendResult.NotApplicable;
        }

        return await IssueAsync(user, rateLimit: true, ct);
    }

    public async Task<ConfirmResult> ConfirmAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return ConfirmResult.Invalid;
        }

        var user = await repos.GetUserByEmailVerifyTokenAsync(Hash(token.Trim()), ct);
        // Підтверджувати можна лише New: заблокований не повинен «розблокуватися» посиланням зі старого листа
        if (user is null || !user.State.IsRestricted())
        {
            return ConfirmResult.Invalid;
        }

        if (user.EmailVerifyTokenExpiry is not { } expiry || expiry < clock.GetUtcNow().UtcDateTime)
        {
            return ConfirmResult.Expired;
        }

        user.State = (int)UserState.Active;
        user.EmailVerified = true;
        // Токен одноразовий
        user.EmailVerifyTokenHash = null;
        user.EmailVerifyTokenExpiry = null;
        user.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await repos.UpdateUserAsync(user);
        states.Invalidate(user.Id);
        return ConfirmResult.Confirmed;
    }

    private static string Body(string login, string link)
    {
        var name = WebUtility.HtmlEncode(login);
        var url = WebUtility.HtmlEncode(link);
        return $"<p>Вітаємо, {name}!</p>" +
               $"<p>Щоб завершити реєстрацію в OnlineShelf, підтвердіть пошту: <a href=\"{url}\">підтвердити</a>.</p>" +
               $"<p>Посилання діє 24 години. Якщо ви не реєструвалися, просто проігноруйте цей лист.</p>";
    }
}
