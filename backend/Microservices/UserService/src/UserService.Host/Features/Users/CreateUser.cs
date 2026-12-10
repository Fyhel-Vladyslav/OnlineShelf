using FastEndpoints;
using MediatR;
using ErrorOr;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Serilog;
using UserService.src.UserService.Repository.EfCore.Entities;
using UserService.src.UserService.Common.DTOs;
using UserService.src.UserService.Common.Interfaces;
using UserService.src.UserService.Common;
using UserService.Extentions;
using UserService.src.UserService.Host.Features.Email;

namespace UserService.src.UserService.Host.Features.Users;
public sealed record CreateUserCommand(CreateUserDto newUser) : IRequest<ErrorOr<UserDto>>;
internal sealed class CreateUserCommandValidator : AbstractValidator<CreateUserCommand>
{

    public CreateUserCommandValidator()
    {
        RuleFor(v => v.newUser.Email)
            .NotEmpty().WithMessage("Email is required.")
            .MaximumLength(200).WithMessage("Email must not exceed 200 characters.")
            ;
        RuleFor(v => v.newUser.Login)
            .NotEmpty().WithMessage("Login is required.")
            .MaximumLength(200).WithMessage("Login must not exceed 200 characters.")
            ;
    }

}
public class CreateUserCommandHandler(
    IPasswordHasher<User> passwordHasher,
    IUserRepository repos,
    IRoleResolver roleResolver,
    IEmailConfirmationService emailConfirmation
    ) : Endpoint<CreateUserCommand, UserDto>
{
    private static readonly List<string> DefaultRoles = ["User"];

    public override void Configure()
    {
        Post(ApiRoutes.AddUser);
        AllowAnonymous(); // самореєстрація; токен, якщо є, усе одно розбирається (див. роль Admin нижче)
    }

    public override async Task HandleAsync(CreateUserCommand request, CancellationToken ct)
    {
        Log.Information("Got create user request");
        // Пароль у лог не потрапляє
        Log.Debug("-->request: login {Login}, email {Email}", request.newUser.Login, request.newUser.Email);
        var user = FromDTO(request.newUser);

        // Користувача з панелі керування створює адміністратор: пошту він відповідає, тож обліковий запис одразу активний.
        // Самореєстрація дає New і лист підтвердження.
        var createdByAdmin = User.IsAdmin();
        user.State = (int)(createdByAdmin ? UserState.Active : UserState.New);
        user.EmailVerified = createdByAdmin;

        if (!await repos.CheckUserLoginAndEmailUniqueAsync(request.newUser.Login, request.newUser.Email, ct))
        {
            Log.Debug("User with login [{@Login}] or email [{@Email}] already exists", request.newUser.Login, request.newUser.Email);
            await Send.ResultAsync(TypedResults.Conflict());
            return;
        }


        var newUser = await repos.CreateUserAsync(user, ct);
        Log.Debug("User without roles created: {@NewUser}", newUser);
        
        // Реєстрація відкрита, тож клієнтові не можна довіряти вибір ролей: інакше будь-хто видав би собі Admin.
        // Ролі з запиту беруться лише від адміністратора (створення користувача з панелі керування).
        var roles = User.IsAdmin() && request.newUser.Roles is { Count: > 0 } ? request.newUser.Roles : DefaultRoles;
        Log.Debug("Adding roles: {@Roles}", roles);
        await roleResolver.ResolveRolesAsync(roles, newUser.Id);
        Log.Debug("Roles successfully added");

        if (!createdByAdmin)
        {
            // Збій пошти не ламає реєстрацію: лист можна запросити повторно
            await emailConfirmation.IssueAsync(newUser, rateLimit: false, ct);
        }
        
        Log.Information("New user created: {@NewUser}", newUser);
        await Send.OkAsync(newUser.ToDto(), cancellation: ct);
    }
    private User FromDTO(CreateUserDto dto)
    {
        var newUser = new User
        {
            Id = Guid.NewGuid(),
            Login = String.IsNullOrEmpty(dto.Login) ? dto.Email : dto.Login,
            Email = dto.Email,
            PasswordHash = "",
            DateCreated = DateTime.UtcNow

        };
        /// create dto with password field
        newUser.PasswordHash = passwordHasher.HashPassword(newUser, dto.Password);

        return newUser;
    }
}
