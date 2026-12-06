using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Gateway.Tests;

public class BlockedUserMiddlewareTests
{
    private sealed class FakeClient(AccountAccess? result) : IUserStatusClient
    {
        public int Calls { get; private set; }
        public string? LastToken { get; private set; }

        public Task<AccountAccess?> GetAccessAsync(string bearerToken, CancellationToken ct)
        {
            Calls++;
            LastToken = bearerToken;
            return Task.FromResult(result);
        }
    }

    private static DefaultHttpContext Context(bool authenticated, Guid? userId = null, string token = "tok")
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        if (authenticated)
        {
            var identity = new ClaimsIdentity(new[] { new Claim("nameid", (userId ?? Guid.NewGuid()).ToString()) }, "test");
            context.User = new ClaimsPrincipal(identity);
            context.Request.Headers.Authorization = $"Bearer {token}";
        }

        return context;
    }

    private static async Task<bool> Run(DefaultHttpContext context, IUserStatusClient client, IMemoryCache cache)
    {
        var nextCalled = false;
        var middleware = new BlockedUserMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        await middleware.InvokeAsync(
            context, client, cache,
            Options.Create(new AccountStateOptions { CacheSeconds = 30 }),
            NullLogger<BlockedUserMiddleware>.Instance);
        return nextCalled;
    }

    private static IMemoryCache NewCache() => new MemoryCache(new MemoryCacheOptions());

    [Fact]
    public async Task Anonymous_request_is_not_checked()
    {
        var client = new FakeClient(AccountAccess.Blocked);
        Assert.True(await Run(Context(authenticated: false), client, NewCache()));
        Assert.Equal(0, client.Calls);
    }

    [Fact]
    public async Task Active_user_passes_and_caller_token_is_forwarded()
    {
        var client = new FakeClient(AccountAccess.Allowed);
        Assert.True(await Run(Context(true, token: "abc"), client, NewCache()));
        Assert.Equal("abc", client.LastToken);
    }

    [Fact]
    public async Task Blocked_user_gets_403_with_code_and_request_is_not_routed()
    {
        var context = Context(true);
        Assert.False(await Run(context, new FakeClient(AccountAccess.Blocked), NewCache()));
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);

        context.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal("user_blocked", doc.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Restricted_user_gets_403_email_not_confirmed_outside_allowed_paths()
    {
        var context = Context(true);
        context.Request.Path = "/shelfs/item-tags/add";
        Assert.False(await Run(context, new FakeClient(AccountAccess.Restricted), NewCache()));
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);

        context.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal("email_not_confirmed", doc.RootElement.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("/users/resend-confirmation")]
    [InlineData("/users/refresh-token")]
    [InlineData("/Users/Resend-Confirmation/")]
    public async Task Restricted_user_may_use_allowed_paths(string path)
    {
        var context = Context(true);
        context.Request.Path = path;
        Assert.True(await Run(context, new FakeClient(AccountAccess.Restricted), NewCache()));
    }

    [Fact]
    public async Task Answer_is_cached_per_user()
    {
        var client = new FakeClient(AccountAccess.Allowed);
        var cache = NewCache();
        var userId = Guid.NewGuid();

        await Run(Context(true, userId), client, cache);
        await Run(Context(true, userId), client, cache);
        Assert.Equal(1, client.Calls);

        await Run(Context(true, Guid.NewGuid()), client, cache);
        Assert.Equal(2, client.Calls);
    }

    [Fact]
    public async Task Blocked_answer_is_cached_too()
    {
        var client = new FakeClient(AccountAccess.Blocked);
        var cache = NewCache();
        var userId = Guid.NewGuid();

        await Run(Context(true, userId), client, cache);
        var second = Context(true, userId);
        Assert.False(await Run(second, client, cache));
        Assert.Equal(1, client.Calls);
        Assert.Equal(StatusCodes.Status403Forbidden, second.Response.StatusCode);
    }

    [Fact]
    public async Task Unknown_state_lets_request_through_and_is_not_cached()
    {
        var client = new FakeClient(null);
        var cache = NewCache();
        var userId = Guid.NewGuid();

        Assert.True(await Run(Context(true, userId), client, cache));
        Assert.True(await Run(Context(true, userId), client, cache));
        // UserService недоступний: пропускаємо, але питаємо знову, щоб блокування подіяло, щойно він відновиться
        Assert.Equal(2, client.Calls);
    }
}

public class UserStatusClientTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            return Task.FromResult(respond(request));
        }
    }

    private static (UserStatusClient client, StubHandler handler) Create(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new StubHandler(respond);
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://userservice:8080/") };
        return (new UserStatusClient(http, NullLogger<UserStatusClient>.Instance), handler);
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string body) =>
        new(code) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Ok_means_not_blocked_and_sends_bearer_to_status_route()
    {
        var (client, handler) = Create(_ => Json(HttpStatusCode.OK, "{\"state\":1}"));

        Assert.Equal(AccountAccess.Allowed, await client.GetAccessAsync("tok", CancellationToken.None));
        Assert.Equal("http://userservice:8080/users/me/status", handler.Last!.RequestUri!.ToString());
        Assert.Equal("Bearer", handler.Last.Headers.Authorization!.Scheme);
        Assert.Equal("tok", handler.Last.Headers.Authorization.Parameter);
    }

    [Fact]
    public async Task Forbidden_with_blocked_code_means_blocked()
    {
        var (client, _) = Create(_ => Json(HttpStatusCode.Forbidden, "{\"code\":\"user_blocked\",\"message\":\"x\"}"));
        Assert.Equal(AccountAccess.Blocked, await client.GetAccessAsync("tok", CancellationToken.None));
    }

    [Fact]
    public async Task Ok_with_state_new_is_restricted()
    {
        var (client, _) = Create(_ => Json(HttpStatusCode.OK, "{\"state\":0,\"stateName\":\"New\"}"));
        Assert.Equal(AccountAccess.Restricted, await client.GetAccessAsync("tok", CancellationToken.None));
    }

    [Fact]
    public async Task Forbidden_with_email_not_confirmed_code_is_restricted()
    {
        var (client, _) = Create(_ => Json(HttpStatusCode.Forbidden, "{\"code\":\"email_not_confirmed\",\"message\":\"x\"}"));
        Assert.Equal(AccountAccess.Restricted, await client.GetAccessAsync("tok", CancellationToken.None));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("{\"code\":\"something_else\"}")]
    public async Task Plain_forbidden_is_not_a_block(string body)
    {
        // 403 буває й за браком ролі: це не блокування, а стан просто невідомий
        var (client, _) = Create(_ => Json(HttpStatusCode.Forbidden, body));
        Assert.Null(await client.GetAccessAsync("tok", CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Other_statuses_are_unknown(HttpStatusCode code)
    {
        var (client, _) = Create(_ => new HttpResponseMessage(code));
        Assert.Null(await client.GetAccessAsync("tok", CancellationToken.None));
    }

    [Fact]
    public async Task Network_failure_is_unknown()
    {
        var (client, _) = Create(_ => throw new HttpRequestException("down"));
        Assert.Null(await client.GetAccessAsync("tok", CancellationToken.None));
    }
}
