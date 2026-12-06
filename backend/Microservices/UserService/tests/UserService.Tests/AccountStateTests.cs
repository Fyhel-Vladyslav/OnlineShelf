using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using UserService.Extentions;
using UserService.src.UserService.Common;
using UserService.src.UserService.Common.Interfaces;
using UserService.src.UserService.Repository.EfCore;
using UserService.src.UserService.Repository.EfCore.Entities;

namespace UserService.Tests;

public class UserStateEnumTests
{
    // Числа лежать у БД і дублюються на фронтенді (userState.ts): зміна порядку зламала б усіх користувачів
    [Theory]
    [InlineData(UserState.New, 0)]
    [InlineData(UserState.Active, 1)]
    [InlineData(UserState.Blocked, 2)]
    public void Values_are_stable(UserState state, int expected) => Assert.Equal(expected, (int)state);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(-1, false)]
    public void Only_blocked_state_is_blocked(int state, bool blocked) => Assert.Equal(blocked, state.IsBlocked());

    [Theory]
    [InlineData(0, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(-1, false)]
    public void Unknown_state_is_not_defined(int state, bool defined) => Assert.Equal(defined, state.IsDefined());

    [Fact]
    public void Blocked_response_has_stable_code() =>
        Assert.Equal("user_blocked", AccountBlockedResponse.Blocked.Code);
}

public class BlockedUserMiddlewareTests
{
    private sealed class FakeReader(int? state) : IUserStateReader
    {
        public int Calls { get; private set; }

        public Task<int?> GetStateAsync(Guid userId, bool fresh = false, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(state);
        }

        public void Invalidate(Guid userId) { }
    }

    private static DefaultHttpContext Context(bool authenticated)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        if (authenticated)
        {
            var identity = new ClaimsIdentity(new[] { new Claim("nameid", Guid.NewGuid().ToString()) }, "test");
            context.User = new ClaimsPrincipal(identity);
        }

        return context;
    }

    private static async Task<(bool nextCalled, DefaultHttpContext context)> Run(DefaultHttpContext context, FakeReader reader)
    {
        var nextCalled = false;
        var middleware = new BlockedUserMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        await middleware.InvokeAsync(context, reader);
        return (nextCalled, context);
    }

    [Fact]
    public async Task Anonymous_request_passes_without_state_lookup()
    {
        var reader = new FakeReader((int)UserState.Blocked);
        var (next, _) = await Run(Context(authenticated: false), reader);

        Assert.True(next);
        Assert.Equal(0, reader.Calls);
    }

    [Theory]
    [InlineData(UserState.Active)]
    [InlineData(UserState.New)] // правил для New ще немає: він нічого не обмежує
    public async Task Allowed_states_pass(UserState state)
    {
        var (next, context) = await Run(Context(true), new FakeReader((int)state));

        Assert.True(next);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Unknown_user_is_not_blocked()
    {
        var (next, _) = await Run(Context(true), new FakeReader(null));
        Assert.True(next);
    }

    [Fact]
    public async Task Blocked_user_gets_403_with_code_and_next_is_not_called()
    {
        var (next, context) = await Run(Context(true), new FakeReader((int)UserState.Blocked));

        Assert.False(next);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);

        context.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal("user_blocked", doc.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("message").GetString()));
    }
}

public class CachedUserStateReaderTests
{
    private static (CachedUserStateReader reader, IServiceProvider sp) Create()
    {
        var services = new ServiceCollection();
        var dbName = Guid.NewGuid().ToString();
        services.AddLogging();
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddDbContext<DataContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped<IUserRepository, UserRepository>();
        var sp = services.BuildServiceProvider();
        var reader = new CachedUserStateReader(new MemoryCache(new MemoryCacheOptions()), sp.GetRequiredService<IServiceScopeFactory>());
        return (reader, sp);
    }

    private static async Task<Guid> AddUser(IServiceProvider sp, UserState state)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DataContext>();
        var id = Guid.NewGuid();
        db.Users.Add(new User { Id = id, Login = id.ToString("N"), Email = $"{id:N}@example.com", PasswordHash = "x", State = (int)state });
        await db.SaveChangesAsync();
        return id;
    }

    private static async Task SetState(IServiceProvider sp, Guid id, UserState state)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DataContext>();
        (await db.Users.SingleAsync(u => u.Id == id)).State = (int)state;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Reads_state_from_database()
    {
        var (reader, sp) = Create();
        var id = await AddUser(sp, UserState.Blocked);

        Assert.Equal((int)UserState.Blocked, await reader.GetStateAsync(id));
    }

    [Fact]
    public async Task Unknown_user_gives_null_and_is_not_cached()
    {
        var (reader, sp) = Create();
        var id = Guid.NewGuid();
        Assert.Null(await reader.GetStateAsync(id));

        // Користувач з'явився пізніше (наприклад, сідер): без кешу відсутнього він одразу видно
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DataContext>();
            db.Users.Add(new User { Id = id, Login = "late", Email = "late@example.com", PasswordHash = "x", State = (int)UserState.Active });
            await db.SaveChangesAsync();
        }

        Assert.Equal((int)UserState.Active, await reader.GetStateAsync(id));
    }

    [Fact]
    public async Task State_is_cached_until_invalidated()
    {
        var (reader, sp) = Create();
        var id = await AddUser(sp, UserState.Active);
        Assert.Equal((int)UserState.Active, await reader.GetStateAsync(id));

        await SetState(sp, id, UserState.Blocked);

        // Кеш ще тримає старе значення...
        Assert.Equal((int)UserState.Active, await reader.GetStateAsync(id));
        // ...доки адміністратор не скинув його після зміни стану
        reader.Invalidate(id);
        Assert.Equal((int)UserState.Blocked, await reader.GetStateAsync(id));
    }

    [Fact]
    public async Task Fresh_read_bypasses_cache_and_refreshes_it()
    {
        var (reader, sp) = Create();
        var id = await AddUser(sp, UserState.Active);
        await reader.GetStateAsync(id);
        await SetState(sp, id, UserState.Blocked);

        Assert.Equal((int)UserState.Blocked, await reader.GetStateAsync(id, fresh: true));
        Assert.Equal((int)UserState.Blocked, await reader.GetStateAsync(id));
    }
}
