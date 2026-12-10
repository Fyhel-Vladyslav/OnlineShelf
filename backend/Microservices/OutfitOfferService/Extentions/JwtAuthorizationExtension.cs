using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace OutfitOfferService.Extentions;

/// <summary>
/// Перевірка JWT, який видає UserService (HS256, спільний ключ Jwt:SigningKey). Ключ не зберігається в репозиторії:
/// він приходить зі змінної Jwt__SigningKey (docker compose, JWT_SIGNING_KEY у .env) або зі змінної середовища/user-secrets.
/// </summary>
public static class JwtAuthorizationExtension
{
    public const string AdminPolicy = "AdminPolicy";
    public const string DesignerPolicy = "DesignerPolicy";
    public const string PremiumPolicy = "PremiumPolicy";

    public static IServiceCollection AddJwtAuthorization(this IServiceCollection services, IConfiguration configuration)
    {
        var signingKey = configuration["Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32)
        {
            throw new InvalidOperationException(
                "Jwt:SigningKey is not configured or shorter than 32 characters (set Jwt__SigningKey / JWT_SIGNING_KEY).");
        }

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),

                    ValidateIssuer = true,
                    ValidIssuer = configuration["Jwt:Authority"],

                    ValidateAudience = true,
                    ValidAudience = configuration["Jwt:Audience"],

                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,

                    RoleClaimType = ClaimTypes.Role,
                    NameClaimType = JwtRegisteredClaimNames.NameId,
                };
            });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(AdminPolicy, p => p.RequireRole("Admin"));
            // Еталонні образи ведуть дизайнери; адміністратор теж може
            options.AddPolicy(DesignerPolicy, p => p.RequireRole("Designer", "Admin"));
            // Перевірка покупки (FR-6) лише для преміум-користувача; адміністратор для діагностики
            options.AddPolicy(PremiumPolicy, p => p.RequireRole("PremiumUser", "Admin"));
        });

        return services;
    }
}
