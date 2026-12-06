using UserService.src.UserService.Repository.EfCore.Entities;

namespace UserService.src.UserService.Common;
public class ApiRoutes
{
    public const string UserIdParam = "{userId}";

    public const string Users = "users";
    public const string AddUser = $"{Users}/add-user";
    public const string GetUserById = $"{Users}/getById";
    public const string DeleteUser = $"{Users}/{UserIdParam}";
    public const string UpdateUser = $"{Users}/update-user";

    public const string GetRoles = $"{Users}/get-roles";

    /// <summary>Стан облікового запису поточного користувача (за токеном). Її питає Gateway, щоб перевіряти блокування.</summary>
    public const string MyStatus = $"{Users}/me/status";

    /// <summary>Підтвердження пошти за токеном із листа (анонімно).</summary>
    public const string ConfirmEmail = $"{Users}/confirm-email";
    /// <summary>Повторне надсилання листа підтвердження (потрібен токен користувача зі станом New).</summary>
    public const string ResendConfirmation = $"{Users}/resend-confirmation";

    public const string SignIn = $"{Users}/sign-in";
    public const string RefreshToken = $"{Users}/refresh-token";
    public const string VerifyPassword = $"{Users}/verify-user-password";

}
