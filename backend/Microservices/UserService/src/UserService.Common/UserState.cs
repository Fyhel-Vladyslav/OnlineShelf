namespace UserService.src.UserService.Common;

/// <summary>
/// Стан облікового запису (колонка Users.State, int). Числові значення збережені в БД, тому їх не можна міняти місцями.
/// Той самий порядок і ті самі назви на фронтенді: webui/src/api/users/userState.ts.
/// </summary>
public enum UserState
{
    /// <summary>Щойно зареєстрований, пошту не активовано. Правил для цього стану ще немає (PLAN_09), тож він не обмежує дій.</summary>
    New = 0,

    /// <summary>Активний користувач.</summary>
    Active = 1,

    /// <summary>Заблокований: жодних дій, вхід і оновлення токена відхиляються.</summary>
    Blocked = 2,
}

public static class UserStateExtensions
{
    /// <summary>Чи заборонено станові будь-які дії. Зараз це лише Blocked; New з'явиться тут, коли буде активація пошти.</summary>
    public static bool IsBlocked(this int state) => state == (int)UserState.Blocked;

    public static bool IsDefined(this int state) => Enum.IsDefined(typeof(UserState), state);
}

/// <summary>
/// Тіло відповіді 403 для заблокованого користувача. Поле Code стабільне: за ним клієнт відрізняє блокування від звичайної
/// відсутності прав (теж 403). Ту саму форму повертає й Gateway.
/// </summary>
public sealed record AccountBlockedResponse(string Code, string Message)
{
    public const string BlockedCode = "user_blocked";

    public static readonly AccountBlockedResponse Blocked = new(
        BlockedCode,
        "Обліковий запис заблоковано. Ви не можете виконувати жодних дій, зверніться до адміністратора.");
}
