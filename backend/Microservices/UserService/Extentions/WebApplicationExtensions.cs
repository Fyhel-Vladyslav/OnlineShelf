using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using UserService.src.UserService.Repository.EfCore;

namespace UserService.Extentions.DependencyInjection
{
    public static class WebApplicationExtensions
    {
        public static WebApplication UseUsersInfrastucture (this WebApplication app)
        {

            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<DataContext>();
                if (app.Environment.IsDevelopment())
                {
                    db.Database.ExecuteSqlRaw(@"CREATE SCHEMA IF NOT EXISTS user_service;");

                    db.Database.Migrate();
                }
            }
            
            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }
            
            app.UseRouting();
            //app.UseCors("FrontendPolicy");

            app.UseAuthentication();
            // Одразу після автентифікації й до авторизації: заблокований не повинен дістатися ні до ендпоінтів, ні до перевірки ролей
            app.UseAccountStateGuard();
            app.UseAuthorization();
            
            // Раніше тут був Configurator, що робив AllowAnonymous усім ендпоінтам одразу. Його прибрано: доступ
            // задається в Configure() кожного ендпоінта. CORS preflight обслуговує Gateway, а не цей сервіс.
            app.UseFastEndpoints();

            return app;
        }    
    }
}
