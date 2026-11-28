using System.Globalization;
using PersonalizationService.Extentions;

// Числа в query і JSON парсяться з крапкою незалежно від локалі машини (на uk-UA кома)
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseInfrastructure();

app.Run();

// Для WebApplicationFactory у тестах
public partial class Program;
