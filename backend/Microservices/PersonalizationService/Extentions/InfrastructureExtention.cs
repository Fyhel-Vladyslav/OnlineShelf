using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using PersonalizationService.src.PersonalizationService.Host.Services;
using PersonalizationService.src.PersonalizationService.Host.Services.Profile;
using PersonalizationService.src.PersonalizationService.Host.Services.Reports;
using PersonalizationService.src.PersonalizationService.Repository.EfCore;

namespace PersonalizationService.Extentions;

public static class InfrastructureExtention
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen();

        services.AddSingleton(TimeProvider.System);

        // JWT від UserService (ключ із Jwt__SigningKey), ролі Admin для звітів
        services.AddJwtAuthorization(configuration);

        // --- БД: схема personalization_service у спільній onlineShelf_db ---
        services.AddDbContext<DataContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("PersonalizationDbConnection"),
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", DataContext.Schema)));
        services.AddPersonalizationDatabaseInitialization();

        services.Configure<PersonalizationOptions>(configuration.GetSection(PersonalizationOptions.SectionName));
        services.AddScoped<TryEventService>();
        services.AddScoped<PromptService>();
        services.AddScoped<ProfileService>();
        services.AddScoped<ReportService>();
        // Після ініціалізації БД (хости стартують у порядку реєстрації)
        services.AddHostedService<ProfileWarmupService>();

        // gRPC-сервер GetProfile для OutfitOfferService
        services.AddGrpc();

        services.AddFastEndpoints();

        return services;
    }
}
