using System.Security.Claims;

namespace UserService.Extentions;

/// <summary>
/// Хто робить запит, за JWT, який видає сам UserService: userId лежить у claim nameid, ролі в claim ролі.
/// Той самий набір методів (з тим самим змістом) є в усіх сервісах: спільної бібліотеки між ними немає.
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

    /// <summary>Чи може користувач діяти від імені userId: це він сам або адміністратор.</summary>
    public static bool CanActFor(this ClaimsPrincipal user, Guid userId) =>
        userId != Guid.Empty && (user.IsAdmin() || user.GetUserId() == userId);
}
