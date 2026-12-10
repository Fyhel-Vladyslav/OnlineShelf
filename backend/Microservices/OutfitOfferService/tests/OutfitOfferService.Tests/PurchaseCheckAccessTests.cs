using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OutfitOfferService.Extentions;
using OutfitOfferService.src.OutfitOfferService.Host.Services.PurchaseCheck;

namespace OutfitOfferService.Tests;

public class PurchaseCheckAccessTests
{
    private static async Task<bool> IsAllowed(params string[] roles)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SigningKey"] = new string('k', 40),
            ["Jwt:Authority"] = "https://localhost",
            ["Jwt:Audience"] = "test",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddJwtAuthorization(config);
        await using var provider = services.BuildServiceProvider();

        var identity = new ClaimsIdentity(roles.Select(r => new Claim(ClaimTypes.Role, r)), "test");
        var result = await provider.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(new ClaimsPrincipal(identity), JwtAuthorizationExtension.PremiumPolicy);
        return result.Succeeded;
    }

    [Theory]
    [InlineData("PremiumUser", true)]
    [InlineData("Admin", true)]
    [InlineData("User", false)]
    [InlineData("Designer", false)]
    public async Task PremiumPolicy_AllowsOnlyPremiumAndAdmin(string role, bool expected) =>
        Assert.Equal(expected, await IsAllowed(role));

    [Fact]
    public async Task PremiumPolicy_RejectsRolelessToken() => Assert.False(await IsAllowed());

    private static HttpContext ContextOf(Guid userId) => new DefaultHttpContext
    {
        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "test")),
    };

    [Fact]
    public void RateLimit_BlocksAfterLimit_PerUserFromToken()
    {
        var options = new PurchaseCheckOptions { ThrottlePerMinute = 2 };
        using var limiter = PartitionedRateLimiter.Create<HttpContext, string>(c => PurchaseCheckRateLimit.Partition(c, options));
        var user = Guid.NewGuid();

        Assert.True(limiter.AttemptAcquire(ContextOf(user)).IsAcquired);
        Assert.True(limiter.AttemptAcquire(ContextOf(user)).IsAcquired);
        Assert.False(limiter.AttemptAcquire(ContextOf(user)).IsAcquired);
        Assert.True(limiter.AttemptAcquire(ContextOf(Guid.NewGuid())).IsAcquired); // інший користувач не страждає
    }
}
