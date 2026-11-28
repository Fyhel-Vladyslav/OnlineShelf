using System.Security.Claims;

namespace PersonalizationService.Extentions;

/// <summary>
/// Хто робить запит, за JWT від UserService: userId лежить у claim nameid, ролі в claim ролі.
/// Той самий набір методів є в усіх сервісах: спільної бібліотеки між ними немає.
/// </summary>
public static class ClaimsPrincipalExtensions
{
    public const string AdminRole = "Admin";

    /// <summary>Id користувача з токена або Guid.Empty, якщо запит без дійсного токена.</summary>
    public static Guid GetUserId(this ClaimsPrincipal user)
    {
        foreach (var type in new[] { ClaimTypes.NameIdentifier, "nameid", "sub" })
        {
            if (Guid.TryParse(user.FindFirstValue(type), out var id) && id != Guid.Empty)
            {
                return id;
            }
        }

        return Guid.Empty;
    }

    public static bool IsAdmin(this ClaimsPrincipal user) => user.IsInRole(AdminRole);

    /// <summary>
    /// На чий userId виконувати запит. Клієнт може й далі надсилати userId (так було до авторизації), але він
    /// мусить збігатися з токеном; діяти від чужого імені може лише адміністратор. Порожній userId означає «я».
    /// false, якщо запит від чужого імені без права на це (відповідь 403).
    /// </summary>
    public static bool TryResolveUserId(this ClaimsPrincipal user, Guid requested, out Guid resolved)
    {
        var caller = user.GetUserId();
        if (caller == Guid.Empty)
        {
            resolved = Guid.Empty;
            return false;
        }

        if (requested == Guid.Empty || requested == caller || user.IsAdmin())
        {
            resolved = requested == Guid.Empty ? caller : requested;
            return true;
        }

        resolved = Guid.Empty;
        return false;
    }
}
