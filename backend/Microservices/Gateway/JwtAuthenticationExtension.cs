using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

/// <summary>
/// Gateway відсікає запити без дійсного JWT ще до маршрутизації (Ocelot: AuthenticationOptions у ocelot.json). Ролі й
/// власність перевіряє кожен сервіс сам, бо до сервісів можна дістатися й повз Gateway. Ключ той самий, що в UserService
/// (Jwt__SigningKey з .env), у репозиторії його немає.
/// </summary>
public static class JwtAuthenticationExtension
{
    public const string AdminPolicy = "AdminPolicy";

    public static IServiceCollection AddGatewayJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var signingKey = configuration["Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32)
        {
            throw new InvalidOperationException(
                "Jwt:SigningKey is not configured or shorter than 32 characters (set Jwt__SigningKey / JWT_SIGNING_KEY).");
        }

        // Ім'я схеми "Bearer" збігається з AuthenticationProviderKeys в ocelot.json
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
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

        services.AddAuthorization(options => options.AddPolicy(AdminPolicy, p => p.RequireRole("Admin")));

        return services;
    }
}
