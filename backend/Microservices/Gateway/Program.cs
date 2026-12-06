//var builder = WebApplication.CreateBuilder(args);

//// Add services to the container.

//builder.Services.AddControllers();
//// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
//builder.Services.AddEndpointsApiExplorer();
//builder.Services.AddSwaggerGen();

//var app = builder.Build();

//// Configure the HTTP request pipeline.
//if (app.Environment.IsDevelopment())
//{
//    app.UseSwagger();
//    app.UseSwaggerUI();
//}

//app.UseHttpsRedirection();

//app.UseAuthorization();

//app.MapControllers();

//app.Run();

using Microsoft.AspNetCore.Mvc;
using Ocelot.DependencyInjection;
using Ocelot.Middleware;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCors(options =>
{
    options.AddPolicy("CorsPolicy", policy =>
    {
        policy.WithOrigins("http://localhost:5173") // ��� ��������
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials();
    });
});

builder.Services.AddHttpClient();

// JWT: the gateway rejects requests without a valid token before routing (see AuthenticationOptions in ocelot.json)
builder.Services.AddGatewayJwtAuthentication(builder.Configuration);
// Блокування користувача: Gateway питає UserService про стан власника токена (кеш на AccountState:CacheSeconds)
builder.Services.AddGatewayAccountState(builder.Configuration);
builder.Configuration.AddJsonFile("ocelot.json", optional: false, reloadOnChange: true);

// --- 2. Register Ocelot Services ---
// This registers all the necessary Ocelot services (like routing engine) for dependency injection.
builder.Services.AddOcelot();


var app = builder.Build();

app.MapGet("/", () => "Gateway is running");

app.MapGet("/test/users", async ([FromServices] HttpClient http) =>
{
    return await http.GetStringAsync("http://user-service:8080/ping");
}).RequireAuthorization(JwtAuthenticationExtension.AdminPolicy);

app.MapGet("/test/shelfs", async ([FromServices] HttpClient http) =>
{
    return await http.GetStringAsync("http://shelfs-service:8080/ping");
}).RequireAuthorization(JwtAuthenticationExtension.AdminPolicy);

app.MapGet("/test/offers", async ([FromServices] HttpClient http) =>
{
    return await http.GetStringAsync("http://outfit-offer-service:8080/ping");
}).RequireAuthorization(JwtAuthenticationExtension.AdminPolicy);
// Test endpoint: calls user-service
app.MapGet("/test", async () =>
{
    using var client = new HttpClient();
    var userResponse = await client.GetStringAsync("http://user-service/api/user/test");
    return $"Gateway received -> {userResponse}";
}).RequireAuthorization(JwtAuthenticationExtension.AdminPolicy);

app.UseCors("CorsPolicy");

app.UseAuthentication();
app.UseAuthorization();
// Заблокований користувач отримує 403 user_blocked ще до маршрутизації (лише для запитів із дійсним токеном)
app.UseGatewayAccountState();

await app.UseOcelot();

app.Run();