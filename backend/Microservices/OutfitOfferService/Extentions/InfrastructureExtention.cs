using Clothing;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using OutfitOfferService.src.OutfitOfferService.Common.Interfaces;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Reference;
using OutfitOfferService.src.OutfitOfferService.Repository.EfCore;
using ImageProcessorClient = ImageService.Protos.ImageProcessor.ImageProcessorClient;
using ClothingAnalyzerClient = Clothing.ClothingAnalyzer.ClothingAnalyzerClient;
using OutfitOfferService.src.OutfitOfferService.Host.Features.GetWeather;
using OutfitOfferService.src.OutfitOfferService.Host.Features.Services;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Grpc;
using OutfitOfferService.src.OutfitOfferService.Host.Services.OutfitGeneration;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Personalization;
using OutfitOfferService.src.OutfitOfferService.Host.Services.PurchaseCheck;
using OutfitOfferService.src.OutfitOfferService.Host.Services.Suggestions;
using NetworkClient = OutfitNetworkService.Protos.OutfitNetworkService.OutfitNetworkServiceClient;
using WardrobeClient = ShelfsService.Protos.Wardrobe.WardrobeClient;
using PersonalizationClient = PersonalizationService.Protos.PersonalizationService.PersonalizationServiceClient;

namespace OutfitOfferService.Extentions
{
    public static class InfrastructureExtention
    {
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration,
            IHostEnvironment env)
        {
            services.AddJwtAuthorization(configuration);
            services.AddControllers();
            services.AddEndpointsApiExplorer();
            services.AddSwaggerGen();

            services.AddSingleton(TimeProvider.System);

            // --- Погода ---
            services.Configure<WeatherOptions>(configuration.GetSection(WeatherOptions.SectionName));
            services.AddHttpClient<IWeatherClient, OpenWeatherClient>(client =>
            {
                client.BaseAddress = new Uri("https://api.openweathermap.org/");
            });
            services.AddDistributedMemoryCache();
            services.AddScoped<IWeatherService, WeatherService>();
            services.AddSingleton<WeatherMappingExtension>();

            // --- gRPC-клієнти: гардероб (ShelfsService) і модель сумісності (OutfitNetworkService) ---
            services.AddGrpcClient<WardrobeClient>(o =>
                o.Address = new Uri(configuration["GrpcSettings:ShelfsServiceUrl"] ?? "http://shelfsservice:8082"));
            services.AddGrpcClient<NetworkClient>(o =>
                o.Address = new Uri(configuration["GrpcSettings:OutfitNetworkServiceUrl"] ?? "http://outfitnetworkservice:8080"));

            services.AddScoped<IWardrobeProvider, ShelfsWardrobeProvider>();

            // --- Персональні множники: профіль з PersonalizationService (окремий h2c-порт gRPC) ---
            services.Configure<PersonalizationOptions>(configuration.GetSection(PersonalizationOptions.SectionName));
            services.AddGrpcClient<PersonalizationClient>(o =>
                o.Address = new Uri(configuration["GrpcSettings:PersonalizationServiceUrl"] ?? "http://personalizationservice:8082"));
            services.AddScoped<IPersonalizationProfileProvider, GrpcPersonalizationProfileProvider>();
            services.AddScoped<IPersonalizationContext, PersonalizationContext>();

            // IOutfitScorer = персоналізація поверх моделі; без профілю в контексті (Gap Analysis, прогрів) вона прозора
            services.AddScoped<NetworkOutfitScorer>();
            services.AddScoped<IOutfitScorer>(sp => new PersonalizedOutfitScorer(
                sp.GetRequiredService<NetworkOutfitScorer>(),
                sp.GetRequiredService<IPersonalizationContext>(),
                sp.GetRequiredService<ISlotResolver>(),
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<PersonalizationOptions>>()));

            // --- Бізнес-логіка підбору образу ---
            services.Configure<OutfitGenerationOptions>(configuration.GetSection(OutfitGenerationOptions.SectionName));
            services.AddSingleton<ISlotResolver, SlotResolver>();
            services.AddSingleton<IConstraintFilter, ConstraintFilter>();
            services.AddScoped<IOutfitGenerator, BeamSearchOutfitGenerator>();
            services.AddScoped<IOutfitOfferOrchestrator, OutfitOfferOrchestrator>();
            services.AddHostedService<OutfitGenerationWarmupService>();

            // --- Еталонні образи дизайнера: БД (схема outfit_offer_service в onlineShelf_db), ImageService, Parse, черга ---
            services.AddDbContext<DataContext>(options =>
                options.UseNpgsql(configuration.GetConnectionString("OfferDbConnection"),
                    npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", DataContext.Schema)));
            // Ініціалізація БД реєструється раніше за воркер: хости стартують у порядку реєстрації
            services.AddOfferDatabaseInitialization();

            services.AddGrpcClient<ImageProcessorClient>(o =>
                o.Address = new Uri(configuration["GrpcSettings:ImageServiceUrl"] ?? "http://imageservice:8080"));
            services.AddGrpcClient<ClothingAnalyzerClient>(o =>
                o.Address = new Uri(configuration["GrpcSettings:ParseImageServiceUrl"] ?? "http://parseimageservice:50051"));

            services.Configure<ReferenceProcessingOptions>(configuration.GetSection(ReferenceProcessingOptions.SectionName));
            services.AddScoped<IReferenceImageStore, GrpcReferenceImageStore>();
            services.AddScoped<IOutfitPhotoAnalyzer, GrpcOutfitPhotoAnalyzer>();
            services.AddScoped<IReferencePhotoRepository, ReferencePhotoRepository>();
            services.AddScoped<ReferencePhotoProcessor>();
            services.AddScoped<ReferencePhotoIntake>();
            services.AddScoped<ReferenceBatchRemover>();
            services.AddHostedService<ReferencePhotoWorker>();

            // Gap Analysis: кеш схвалених еталонів у пам'яті і сервіс порад
            services.Configure<GapAnalysisOptions>(configuration.GetSection(GapAnalysisOptions.SectionName));
            services.AddSingleton<ReferenceCatalog>();
            services.AddScoped<GapSuggestionService>();

            // Перевірка покупки (FR-6): розбір фото кандидата, кеш за хешем, сервіс і ліміт запитів
            services.Configure<PurchaseCheckOptions>(configuration.GetSection(PurchaseCheckOptions.SectionName));
            services.AddMemoryCache();
            services.AddScoped<IClothingPhotoAnalyzer, GrpcClothingPhotoAnalyzer>();
            services.AddScoped<CandidateAnalysisCache>();
            services.AddScoped<PurchaseCheckService>();
            var purchaseCheckOptions = configuration.GetSection(PurchaseCheckOptions.SectionName).Get<PurchaseCheckOptions>()
                                       ?? new PurchaseCheckOptions();
            services.AddRateLimiter(limiter => PurchaseCheckRateLimit.Configure(limiter, purchaseCheckOptions));

            services.AddFastEndpoints();

            return services;
        }
    }
}
