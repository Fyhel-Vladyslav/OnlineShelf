using UserService.src.UserService.Common;
using UserService.src.UserService.Repository.EfCore.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace UserService.src.UserService.Repository.EfCore;
public static class DatabaseSeeder
{
    private const int AdminRoleId = 1;
    private const int UserRoleId = 2;
    private const int PremiumUserRoleId = 3;
    private const int DesignerRoleId = 4;

    private static readonly DateTime SeedDate = new(2025, 10, 19, 18, 51, 04, DateTimeKind.Utc);

    // Для кожної ролі по одному юзеру; "test" навмисно без ролі
    private static readonly SeedUser[] SeedUsersList =
    [
        new(Guid.Parse("d1437f42-8b54-4a02-b0a5-800426cd7580"), "admin", "admin@example.com", AdminRoleId),
        new(Guid.Parse("2c9d6f42-8b54-4a02-b0a5-800426cd7582"), "user", "user@example.com", UserRoleId),
        new(Guid.Parse("2c9d6f42-8b54-4a02-b0a5-800426cd7583"), "premium", "premium@example.com", PremiumUserRoleId),
        new(Guid.Parse("2c9d6f42-8b54-4a02-b0a5-800426cd7584"), "designer", "designer@example.com", DesignerRoleId),
        new(Guid.Parse("2c9d6f42-8b54-4a02-b0a5-800426cd7581"), "test", "test@example.com", null),
    ];

    private sealed record SeedUser(Guid Id, string Login, string Email, int? RoleId);

    public static async Task SeedAsync(DataContext db)
    {
        // Ensure database and schema exist
        await db.Database.MigrateAsync();

        await SeedRoles(db);
        await SeedUsers(db);
        await SeedUserRoleLinks(db);

        await db.SaveChangesAsync();
    }

    private static async Task SeedRoles(DataContext db)
    {
        if (await db.Roles.AnyAsync()) return;

        db.Roles.AddRange(
            new Role { Id = AdminRoleId, Name = "Admin", Description = "System administrator" },
            new Role { Id = UserRoleId, Name = "User", Description = "Regular user" },
            new Role { Id = PremiumUserRoleId, Name = "PremiumUser", Description = "Paid premium account" },
            new Role { Id = DesignerRoleId, Name = "Designer", Description = "Designer role" }
        );
    }

    private static async Task SeedUsers(DataContext db)
    {
        if (await db.Users.AnyAsync()) return;

        var hasher = new PasswordHasher<User>();

        foreach (var seed in SeedUsersList)
        {
            var user = new User
            {
                Id = seed.Id,
                Login = seed.Login,
                Email = seed.Email,
                State = (int)UserState.Active,
                EmailVerified = true,
                PasswordHash = "",
                DateCreated = SeedDate,
                UpdatedAt = SeedDate
            };
            // Лише для Development (сідер викликається тільки там): пароль збігається з логіном
            user.PasswordHash = hasher.HashPassword(user, seed.Login);
            db.Users.Add(user);
        }
    }

    private static async Task SeedUserRoleLinks(DataContext db)
    {
        if (await db.UserRoleLinks.AnyAsync()) return;

        foreach (var seed in SeedUsersList.Where(u => u.RoleId.HasValue))
        {
            db.UserRoleLinks.Add(new UserRoleLink
            {
                UserId = seed.Id,
                RoleId = seed.RoleId!.Value
            });
        }
    }
}
