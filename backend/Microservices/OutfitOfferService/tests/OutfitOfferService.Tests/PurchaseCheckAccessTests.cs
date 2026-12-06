using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OutfitOfferService.Extentions;
using OutfitOfferService.src.OutfitOfferService.Host.Services.PurchaseCheck;

namespace OutfitOfferService.Tests;

public class PurchaseCheckAccessTests
{
    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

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

    [Fact]
    public void Throttle_BlocksAfterLimit_AndResetsAfterWindow()
    {
        var time = new FixedTime(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        var throttle = new PurchaseCheckThrottle(
            time, Microsoft.Extensions.Options.Options.Create(new PurchaseCheckOptions { ThrottlePerMinute = 2 }));
        var user = Guid.NewGuid();

        Assert.True(throttle.TryAcquire(user));
        Assert.True(throttle.TryAcquire(user));
        Assert.False(throttle.TryAcquire(user));
        Assert.True(throttle.TryAcquire(Guid.NewGuid())); // інший користувач не страждає

        time.Now = time.Now.AddSeconds(61);
        Assert.True(throttle.TryAcquire(user));
    }
}
