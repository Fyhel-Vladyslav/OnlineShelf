using FastEndpoints;
using PersonalizationService.src.PersonalizationService.Host.Grpc;

namespace PersonalizationService.Extentions;

public static class WebApplicationExtensions
{
    public static WebApplication UseInfrastructure(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        // Автентифікації поки немає: усі ендпоінти AllowAnonymous. UseAuthentication/UseAuthorization з'являться
        // разом із JWT для всіх сервісів.
        app.UseFastEndpoints();
        app.MapGrpcService<ProfileGrpcService>();

        return app;
    }
}
