using FastEndpoints;
using MediatR;
using ErrorOr;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Serilog;
using UserService.src.UserService.Repository.EfCore;
using UserService.src.UserService.Repository.EfCore.Entities;
using UserService.src.UserService.Common.DTOs;
using UserService.src.UserService.Common.Interfaces;
using UserService.src.UserService.Common;
using UserService.src.UserService.Host.Features.Roles;
using UserService.Extentions;

namespace UserService.src.UserService.Host.Features.Users;
public sealed record UpdateUserCommand(UpdateUserDto newUser) : IRequest<ErrorOr<UserDto>>;
internal sealed class UpdateUserCommandValidator : AbstractValidator<UpdateUserCommand>
{
    public UpdateUserCommandValidator()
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
public class UpdateUserCommandHandler(
    IUserRepository repos,
    IRoleResolver roleResolver,
    IUserStateReader userStates
    ) : Endpoint<UpdateUserCommand, UserDto>
{

    public override void Configure()
    {
        // Потрібен дійсний токен: профіль міняє сам користувач або адміністратор
        Post(ApiRoutes.UpdateUser);
    }

    public override async Task HandleAsync(UpdateUserCommand request, CancellationToken ct)
    {
        Log.Information("Got update user request");
        Log.Debug("-->request: update of user {UserId}", request.newUser?.Id);
        if (request.newUser == null)
        {
            await Send.ErrorsAsync(400, cancellation: ct);
            return;
        }

        if (!User.CanActFor(request.newUser.Id))
        {
            Log.Warning("User {Caller} tried to update user {Target}", User.GetUserId(), request.newUser.Id);
            await Send.ForbiddenAsync(ct);
            return;
        }
        var user = await repos.GetUserByIdAsync(request.newUser.Id);
        if (user == null)
        {
            Log.Debug("User with id {@Id} not found", request.newUser.Id);
            await Send.NotFoundAsync(cancellation: ct);
            return;
        }
        Log.Debug("User succesfully found {@User}", user);
        // TODO: check unique login/email except current user
        //if (!await repos.CheckUserLoginAndEmailUniqueAsync(request.newUser.Login, request.newUser.Email, ct))
        //{
        //    Logger.LogError("User with login [{Login}] or email [{Email}] already exists", request.newUser.Login, request.newUser.Email);
        //    await Send.ResultAsync(TypedResults.Conflict("User with this login or email already exists"));
        //    return;
        //}

        var isAdmin = User.IsAdmin();

        if (isAdmin)
        {
            // Стан має бути одним зі значень UserState, а адміністратор не може заблокувати сам себе й втратити доступ
            if (!request.newUser.State.IsDefined())
            {
                Log.Warning("Admin {Caller} sent an unknown user state {State}", User.GetUserId(), request.newUser.State);
                await Send.ErrorsAsync(400, cancellation: ct);
                return;
            }

            if (user.Id == User.GetUserId() && request.newUser.State.IsBlocked())
            {
                Log.Warning("Admin {Caller} tried to block themselves", user.Id);
                await Send.ErrorsAsync(400, cancellation: ct);
                return;
            }
        }

        SetUserFromDTO(user, request.newUser, isAdmin);

        Log.Debug("Updating user data without roles: {UserId}", user.Id);
        await repos.UpdateUserAsync(user);
        // Новий стан має подіяти одразу, а не після закінчення кешу
        userStates.Invalidate(user.Id);
        Log.Debug("User data without roles succesfully updated");

        // Ролі, стан і підтвердження пошти міняє лише адміністратор: інакше користувач підвищив би себе сам
        if (isAdmin && request.newUser.Roles is not null)
        {
            Log.Debug("Updating users roles: {@Roles}", request.newUser.Roles);
            await roleResolver.ResolveRolesAsync(request.newUser.Roles, user.Id);
            Log.Debug("User roles succesfully updated");
        }

        Log.Debug("User was updated successfully");
        await Send.OkAsync(user.ToDto(), cancellation: ct);

    }

    private void SetUserFromDTO(User user, UpdateUserDto dto, bool isAdmin)
    {
        user.Login = dto.Login;
        user.Email = dto.Email;
        user.UpdatedAt = DateTime.UtcNow;
        user.Avatar = dto.Avatar;

        if (isAdmin)
        {
            user.State = dto.State;
            user.EmailVerified = dto.EmailVerified;
        }
    }
}
