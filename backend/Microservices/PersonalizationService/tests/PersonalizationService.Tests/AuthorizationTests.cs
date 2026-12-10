using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using PersonalizationService.src.PersonalizationService.Common.Models;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;
using PersonalizationService.src.PersonalizationService.Repository.EfCore.Entities;

namespace PersonalizationService.Tests;

/// <summary>Справжній ASP.NET-конвеєр сервісу з JWT-перевіркою; БД InMemory, фонові сервіси старту вимкнені.</summary>
public sealed class AuthFactory : WebApplicationFactory<Program>
{
    public const string SigningKey = "test-only-signing-key-for-authorization-tests-0123456789";
    public const string Issuer = "https://localhost:5001";
    public const string Audience = "valadij";

    private readonly string _dbName = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // Мінімальний хост читає Jwt:* ще в Program.cs, до ConfigureAppConfiguration фабрики, тож через UseSetting
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("Jwt:Authority", Issuer);
        builder.UseSetting("Jwt:Audience", Audience);
        builder.UseSetting("ConnectionStrings:PersonalizationDbConnection", "Host=unused");

        builder.ConfigureServices(services =>
        {
            // Npgsql-контекст замінюється на InMemory: прибираємо всі його реєстрації (типи опцій EF внутрішні, тож за назвою)
            services.RemoveAll<DbContextOptions<DataContext>>();
            services.RemoveAll<DbContextOptions>();
            foreach (var descriptor in services
                         .Where(d => d.ServiceType.IsGenericType && d.ServiceType.GetGenericArguments().Contains(typeof(DataContext)))
                         .ToList())
            {
                services.Remove(descriptor);
            }
            services.AddDbContext<DataContext>(o => o.UseInMemoryDatabase(_dbName));

            // Ініціалізація БД і прогрів потребують Postgres: у тесті не потрібні
            foreach (var hosted in services
                         .Where(d => d.ServiceType == typeof(IHostedService) &&
                                     (d.ImplementationType?.Name is "PersonalizationDatabaseInitializer" or "ProfileWarmupService"))
                         .ToList())
            {
                services.Remove(hosted);
            }
        });
    }

    public async Task SeedAsync()
    {
        using var scope = Services.CreateScope();
        await DatabaseSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<DataContext>());
    }

    public static string Token(Guid userId, string[]? roles = null, string? key = null, string? audience = null, TimeSpan? lifetime = null)
    {
        var claims = new List<Claim> { new("nameid", userId.ToString()) };
        claims.AddRange((roles ?? ["User"]).Select(r => new Claim(ClaimTypes.Role, r)));

        var now = DateTime.UtcNow;
        var lifespan = lifetime ?? TimeSpan.FromHours(1);
        var token = new JwtSecurityToken(
            Issuer,
            audience ?? Audience,
            claims,
            notBefore: lifespan < TimeSpan.Zero ? now + lifespan - TimeSpan.FromMinutes(1) : now.AddMinutes(-1),
            expires: now + lifespan,
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key ?? SigningKey)), SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

public class AuthorizationTests(AuthFactory factory) : IClassFixture<AuthFactory>
{
    private readonly Guid _alice = Guid.NewGuid();
    private readonly Guid _bob = Guid.NewGuid();

    private HttpClient Client(string? token = null)
    {
        var client = factory.CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    private static HttpContent Json(object body) => JsonContent.Create(body);

    // ---------------------------------------------------------------- автентифікація

    [Fact]
    public async Task Request_without_a_token_is_unauthorized()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().GetAsync("/personalization/tags")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().GetAsync($"/personalization/prompt?userId={_alice}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().PostAsync("/personalization/try", Json(new { }))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().GetAsync("/personalization/reports/summary")).StatusCode);
    }

    [Theory]
    [InlineData("wrong-key")]
    [InlineData("wrong-audience")]
    [InlineData("expired")]
    public async Task Invalid_tokens_are_unauthorized(string defect)
    {
        var token = defect switch
        {
            "wrong-key" => AuthFactory.Token(_alice, key: "another-signing-key-that-is-long-enough-0123456789"),
            "wrong-audience" => AuthFactory.Token(_alice, audience: "someone-else"),
            _ => AuthFactory.Token(_alice, lifetime: TimeSpan.FromMinutes(-5)),
        };

        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(token).GetAsync("/personalization/tags")).StatusCode);
    }

    [Fact]
    public async Task Valid_user_token_reads_the_tag_directory()
    {
        await factory.SeedAsync();

        var response = await Client(AuthFactory.Token(_alice)).GetAsync("/personalization/tags");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("colors_clash", await response.Content.ReadAsStringAsync());
    }

    // ---------------------------------------------------------------- ролі

    [Fact]
    public async Task Reports_are_for_admins_only()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await Client(AuthFactory.Token(_alice)).GetAsync("/personalization/reports/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client(AuthFactory.Token(_alice, ["Designer"])).GetAsync("/personalization/reports/replay")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client(AuthFactory.Token(_bob, ["Admin"])).GetAsync("/personalization/reports/summary")).StatusCode);
    }

    // ---------------------------------------------------------------- userId з токена

    [Fact]
    public async Task Try_takes_the_user_from_the_token_when_the_body_has_none()
    {
        var request = TestData.Request(userId: Guid.Empty);

        var response = await Client(AuthFactory.Token(_alice)).PostAsync("/personalization/try", Json(request));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<DataContext>().TryEvents.SingleAsync(e => e.GenerationId == request.GenerationId);
        Assert.Equal(_alice, stored.UserId);
    }

    [Fact]
    public async Task Try_with_a_body_user_that_differs_from_the_token_is_forbidden_unless_admin()
    {
        var onBehalfOfBob = TestData.Request(userId: _bob);

        var asAlice = await Client(AuthFactory.Token(_alice)).PostAsync("/personalization/try", Json(onBehalfOfBob));
        var asAdmin = await Client(AuthFactory.Token(Guid.NewGuid(), ["Admin"])).PostAsync("/personalization/try", Json(onBehalfOfBob));

        Assert.Equal(HttpStatusCode.Forbidden, asAlice.StatusCode);
        Assert.Equal(HttpStatusCode.OK, asAdmin.StatusCode);
    }

    [Fact]
    public async Task Try_with_the_matching_body_user_is_accepted()
    {
        var response = await Client(AuthFactory.Token(_alice)).PostAsync("/personalization/try", Json(TestData.Request(userId: _alice)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Prompt_query_for_another_user_is_forbidden_but_own_or_omitted_user_is_fine()
    {
        var alice = Client(AuthFactory.Token(_alice));

        Assert.Equal(HttpStatusCode.Forbidden, (await alice.GetAsync($"/personalization/prompt?userId={_bob}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await alice.GetAsync($"/personalization/prompt?userId={_alice}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await alice.GetAsync("/personalization/prompt")).StatusCode);
    }

    // ---------------------------------------------------------------- чужі prompt'и

    [Fact]
    public async Task Prompt_actions_on_someone_elses_prompt_are_not_found_and_change_nothing()
    {
        await factory.SeedAsync();
        var promptId = await CreatePromptForAsync(_alice);
        var bob = Client(AuthFactory.Token(_bob));

        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/personalization/prompt/{promptId}/shown", Json(new { }))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/personalization/prompt/{promptId}/dismiss", Json(new { }))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/personalization/prompt/{promptId}/answer", Json(new { rating = 5, tags = Array.Empty<string>() }))).StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DataContext>();
        Assert.Equal(PromptStatus.Pending, (await db.FeedbackPrompts.SingleAsync(p => p.Id == promptId)).Status);
        Assert.Empty(db.FeedbackResponses.Where(r => r.PromptId == promptId));

        var alice = Client(AuthFactory.Token(_alice));
        Assert.Equal(HttpStatusCode.OK, (await alice.PostAsync($"/personalization/prompt/{promptId}/shown", Json(new { }))).StatusCode);
    }

    [Fact]
    public async Task Owner_can_answer_their_prompt_with_a_valid_token()
    {
        await factory.SeedAsync();
        var promptId = await CreatePromptForAsync(_alice);

        var response = await Client(AuthFactory.Token(_alice))
            .PostAsync($"/personalization/prompt/{promptId}/answer", Json(new { rating = 2, tags = new[] { "colors_clash" } }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>Подія «Спробую» двотижневої давнини з prompt'ом, готовим до показу, напряму в БД.</summary>
    private async Task<Guid> CreatePromptForAsync(Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DataContext>();
        var request = TestData.Request(userId: userId);
        var eventEntity = new TryEvent
        {
            Id = Guid.NewGuid(), UserId = userId, GenerationId = request.GenerationId, ChosenOutfitKey = request.ChosenOutfitKey,
            ChosenPosition = 2, ScorerVersion = "v1", Shown = System.Text.Json.JsonSerializer.Serialize(request.Outfits,
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)),
            CreatedAt = DateTime.UtcNow.AddDays(-2),
        };
        var prompt = new FeedbackPrompt
        {
            Id = Guid.NewGuid(), UserId = userId, TryEventId = eventEntity.Id, OutfitKey = request.ChosenOutfitKey,
            Status = PromptStatus.Pending, CreatedAt = eventEntity.CreatedAt,
        };
        db.TryEvents.Add(eventEntity);
        db.FeedbackPrompts.Add(prompt);
        await db.SaveChangesAsync();
        return prompt.Id;
    }
}
