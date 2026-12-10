using System.Security.Claims;
using OutfitOfferService.Extentions;

namespace OutfitOfferService.Tests;

/// <summary>Хто робить запит і від чийого імені він може діяти (userId з токена, адмін може діяти за іншого).</summary>
public class ClaimsPrincipalTests
{
    private static ClaimsPrincipal Principal(Guid? userId, string claimType = "nameid", params string[] roles)
    {
        var claims = new List<Claim>();
        if (userId is { } id)
        {
            claims.Add(new Claim(claimType, id.ToString()));
        }
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test", ClaimTypes.NameIdentifier, ClaimTypes.Role));
    }

    [Theory]
    [InlineData("nameid")]
    [InlineData(ClaimTypes.NameIdentifier)]
    [InlineData("sub")]
    public void User_id_is_read_from_any_of_the_known_claims(string claimType)
    {
        var id = Guid.NewGuid();

        Assert.Equal(id, Principal(id, claimType).GetUserId());
    }

    [Fact]
    public void Missing_or_malformed_user_id_is_empty()
    {
        Assert.Equal(Guid.Empty, Principal(null).GetUserId());
        Assert.Equal(Guid.Empty, new ClaimsPrincipal(new ClaimsIdentity([new Claim("nameid", "not-a-guid")], "test")).GetUserId());
        Assert.Equal(Guid.Empty, new ClaimsPrincipal().GetUserId());
    }

    [Fact]
    public void Empty_requested_user_resolves_to_the_caller()
    {
        var me = Guid.NewGuid();

        Assert.True(Principal(me).TryResolveUserId(Guid.Empty, out var resolved));
        Assert.Equal(me, resolved);
    }

    [Fact]
    public void Requesting_yourself_is_allowed()
    {
        var me = Guid.NewGuid();

        Assert.True(Principal(me).TryResolveUserId(me, out var resolved));
        Assert.Equal(me, resolved);
    }

    [Fact]
    public void Requesting_someone_else_is_refused_for_users_and_designers()
    {
        var me = Guid.NewGuid();
        var other = Guid.NewGuid();

        Assert.False(Principal(me, "nameid", "User").TryResolveUserId(other, out var asUser));
        Assert.False(Principal(me, "nameid", "Designer").TryResolveUserId(other, out _));
        Assert.Equal(Guid.Empty, asUser);
    }

    [Fact]
    public void Admin_may_act_for_another_user()
    {
        var other = Guid.NewGuid();

        Assert.True(Principal(Guid.NewGuid(), "nameid", "Admin").TryResolveUserId(other, out var resolved));
        Assert.Equal(other, resolved);
    }

    [Fact]
    public void A_caller_without_an_identity_is_never_resolved()
    {
        Assert.False(Principal(null, "nameid", "Admin").TryResolveUserId(Guid.NewGuid(), out _));
        Assert.False(Principal(null).TryResolveUserId(Guid.Empty, out _));
    }
}
