using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UserService.Extentions;
using UserService.src.UserService.Common;
using UserService.src.UserService.Common.Interfaces;
using UserService.src.UserService.Host.Features.Email;
using UserService.src.UserService.Repository.EfCore;
using UserService.src.UserService.Repository.EfCore.Entities;

namespace UserService.Tests;

public class EmailConfirmationServiceTests
{
    private sealed class FakeSender : IEmailSender
    {
        public List<(string To, string Body)> Sent { get; } = [];
        public bool Fail { get; set; }

        public Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default)
        {
            if (Fail) throw new InvalidOperationException("smtp down");
            Sent.Add((toEmail, htmlBody));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Fixture
    {
        public FakeSender Sender { get; } = new();
        public FakeClock Clock { get; } = new(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        public IServiceProvider Sp { get; }
        public IUserStateReader States { get; }
        public EmailConfirmationService Service { get; }
        /// <summary>Репозиторій тієї самої області, що й сервіс (однаковий DbContext).</summary>
        public IUserRepository Repo { get; }

        public Fixture()
        {
            var services = new ServiceCollection();
            var db = Guid.NewGuid().ToString();
            services.AddLogging();
            services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
            services.AddDbContext<DataContext>(o => o.UseInMemoryDatabase(db));
            services.AddScoped<IUserRepository, UserRepository>();
            Sp = services.BuildServiceProvider();
            States = new CachedUserStateReader(new MemoryCache(new MemoryCacheOptions()), Sp.GetRequiredService<IServiceScopeFactory>());
            var scope = Sp.CreateScope();
            Repo = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            Service = new EmailConfirmationService(
                Repo, Sender, States,
                Options.Create(new EmailOptions { ConfirmUrlBase = "http://app/confirm-email" }),
                NullLogger<EmailConfirmationService>.Instance, Clock);
        }

        public async Task<User> AddUser(UserState state = UserState.New)
        {
            using var scope = Sp.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<DataContext>();
            var id = Guid.NewGuid();
            var user = new User { Id = id, Login = id.ToString("N"), Email = $"{id:N}@example.com", PasswordHash = "x", State = (int)state };
            ctx.Users.Add(user);
            await ctx.SaveChangesAsync();
            return user;
        }

        public async Task<User> Reload(Guid id)
        {
            using var scope = Sp.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<DataContext>().Users.AsNoTracking().SingleAsync(u => u.Id == id);
        }

        /// <summary>Токен із посилання в останньому листі.</summary>
        public string LastToken() => Sender.Sent.Last().Body.Split("?token=")[1].Split('"')[0];
    }

    [Fact]
    public async Task Issue_sends_email_with_link_and_stores_only_hash()
    {
        var f = new Fixture();
        var user = await f.AddUser();

        Assert.Equal(ResendResult.Sent, await f.Service.IssueAsync(user, rateLimit: false, default));

        var token = f.LastToken();
        Assert.Equal(64, token.Length);
        var stored = await f.Reload(user.Id);
        Assert.Equal(EmailConfirmationService.Hash(token), stored.EmailVerifyTokenHash);
        Assert.NotEqual(token, stored.EmailVerifyTokenHash);
        Assert.Equal(f.Clock.Now.UtcDateTime + EmailConfirmationService.TokenLifetime, stored.EmailVerifyTokenExpiry);
    }

    [Fact]
    public async Task Confirm_activates_user_and_token_is_single_use()
    {
        var f = new Fixture();
        var user = await f.AddUser();
        await f.Service.IssueAsync(user, false, default);
        var token = f.LastToken();

        Assert.Equal(ConfirmResult.Confirmed, await f.Service.ConfirmAsync(token, default));

        var stored = await f.Reload(user.Id);
        Assert.Equal((int)UserState.Active, stored.State);
        Assert.True(stored.EmailVerified);
        Assert.Null(stored.EmailVerifyTokenHash);
        Assert.Equal(ConfirmResult.Invalid, await f.Service.ConfirmAsync(token, default));
    }

    [Fact]
    public async Task Confirm_resets_cached_state()
    {
        var f = new Fixture();
        var user = await f.AddUser();
        Assert.Equal((int)UserState.New, await f.States.GetStateAsync(user.Id));
        await f.Service.IssueAsync(user, false, default);

        await f.Service.ConfirmAsync(f.LastToken(), default);

        Assert.Equal((int)UserState.Active, await f.States.GetStateAsync(user.Id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("nonsense")]
    public async Task Unknown_token_is_invalid(string token)
    {
        var f = new Fixture();
        await f.Service.IssueAsync(await f.AddUser(), false, default);
        Assert.Equal(ConfirmResult.Invalid, await f.Service.ConfirmAsync(token, default));
    }

    [Fact]
    public async Task Expired_token_is_rejected_and_user_stays_new()
    {
        var f = new Fixture();
        var user = await f.AddUser();
        await f.Service.IssueAsync(user, false, default);
        f.Clock.Now += EmailConfirmationService.TokenLifetime + TimeSpan.FromMinutes(1);

        Assert.Equal(ConfirmResult.Expired, await f.Service.ConfirmAsync(f.LastToken(), default));
        Assert.Equal((int)UserState.New, (await f.Reload(user.Id)).State);
    }

    [Fact]
    public async Task Blocked_user_cannot_unblock_via_old_link()
    {
        var f = new Fixture();
        var user = await f.AddUser();
        await f.Service.IssueAsync(user, false, default);
        var tracked = await f.Repo.GetUserByIdAsync(user.Id);
        tracked!.State = (int)UserState.Blocked;
        await f.Repo.UpdateUserAsync(tracked);

        Assert.Equal(ConfirmResult.Invalid, await f.Service.ConfirmAsync(f.LastToken(), default));
        Assert.Equal((int)UserState.Blocked, (await f.Reload(user.Id)).State);
    }

    [Fact]
    public async Task Resend_is_rate_limited_then_allowed_and_old_token_stops_working()
    {
        var f = new Fixture();
        var user = await f.AddUser();
        await f.Service.IssueAsync(user, false, default);
        var first = f.LastToken();

        Assert.Equal(ResendResult.TooSoon, await f.Service.ResendAsync(user.Id, default));
        Assert.Single(f.Sender.Sent);

        f.Clock.Now += EmailConfirmationService.ResendInterval + TimeSpan.FromSeconds(1);
        Assert.Equal(ResendResult.Sent, await f.Service.ResendAsync(user.Id, default));
        Assert.Equal(2, f.Sender.Sent.Count);

        Assert.Equal(ConfirmResult.Invalid, await f.Service.ConfirmAsync(first, default));
        Assert.Equal(ConfirmResult.Confirmed, await f.Service.ConfirmAsync(f.LastToken(), default));
    }

    [Theory]
    [InlineData(UserState.Active)]
    [InlineData(UserState.Blocked)]
    public async Task Resend_is_not_applicable_for_non_new_user(UserState state)
    {
        var f = new Fixture();
        var user = await f.AddUser(state);
        Assert.Equal(ResendResult.NotApplicable, await f.Service.ResendAsync(user.Id, default));
        Assert.Empty(f.Sender.Sent);
    }

    [Fact]
    public async Task Resend_for_unknown_user_is_not_applicable() =>
        Assert.Equal(ResendResult.NotApplicable, await new Fixture().Service.ResendAsync(Guid.NewGuid(), default));

    [Fact]
    public async Task Mail_failure_does_not_throw_and_user_can_retry()
    {
        var f = new Fixture();
        var user = await f.AddUser();
        f.Sender.Fail = true;

        Assert.Equal(ResendResult.SendFailed, await f.Service.IssueAsync(user, false, default));

        f.Sender.Fail = false;
        f.Clock.Now += EmailConfirmationService.ResendInterval + TimeSpan.FromSeconds(1);
        Assert.Equal(ResendResult.Sent, await f.Service.ResendAsync(user.Id, default));
    }
}
