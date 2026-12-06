namespace UserService.src.UserService.Common;

/// <summary>
/// Стан облікового запису (колонка Users.State, int). Числові значення збережені в БД, тому їх не можна міняти місцями.
/// Той самий порядок і ті самі назви на фронтенді: webui/src/api/users/userState.ts.
/// </summary>
public enum UserState
{
    /// <summary>Щойно зареєстрований, пошту не активовано: доступні лише вхід, підтвердження пошти, повторний лист і вихід.</summary>
    New = 0,

    /// <summary>Активний користувач.</summary>
    Active = 1,

    /// <summary>Заблокований: жодних дій, вхід і оновлення токена відхиляються.</summary>
    Blocked = 2,
}

public static class UserStateExtensions
{
    /// <summary>Чи заборонено станові будь-які дії (лише Blocked).</summary>
    public static bool IsBlocked(this int state) => state == (int)UserState.Blocked;

    /// <summary>Чи обмежено стан: пошту не підтверджено (New), доступні лише дії з RestrictedAllowedPaths.</summary>
    public static bool IsRestricted(this int state) => state == (int)UserState.New;

    public static bool IsDefined(this int state) => Enum.IsDefined(typeof(UserState), state);
}

/// <summary>
/// Тіло відповіді 403 для заблокованого користувача. Поле Code стабільне: за ним клієнт відрізняє блокування від звичайної
/// відсутності прав (теж 403). Ту саму форму повертає й Gateway.
/// </summary>
public sealed record AccountBlockedResponse(string Code, string Message)
{
    public const string BlockedCode = "user_blocked";

    public const string EmailNotConfirmedCode = "email_not_confirmed";

    public static readonly AccountBlockedResponse EmailNotConfirmed = new(
        EmailNotConfirmedCode,
        "Підтвердіть пошту: перейдіть за посиланням із листа або надішліть лист повторно.");

    public static readonly AccountBlockedResponse Blocked = new(
        BlockedCode,
        "Обліковий запис заблоковано. Ви не можете виконувати жодних дій, зверніться до адміністратора.");
}
