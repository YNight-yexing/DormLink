using System.Net.Http;
using Microsoft.Extensions.DependencyInjection;

namespace DormLink.Client.Services;

public static class ClientServiceRegistration
{
    public static IServiceCollection AddDormLinkDataServices(this IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton(settings).AddSingleton<DemoIdentity>().AddSingleton<MockDataStore>();
        services.AddSingleton(sp =>
            {
                var handler = new IdentityHeaderHandler(sp.GetRequiredService<DemoIdentity>())
                { InnerHandler = new HttpClientHandler() };
                return new HttpClient(handler)
                { BaseAddress = new Uri(settings.ServerBaseUrl.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(12) };
            });
        services.AddSingleton<ApiTransport>();
        if (settings.IsApi)
        {
            services.AddSingleton<IStudentDataService, ApiStudentDataService>();
            services.AddSingleton<IAdminDataService, ApiAdminDataService>();
        }
        else
        {
            services.AddSingleton<IStudentDataService>(sp => new MockStudentDataService(sp.GetRequiredService<MockDataStore>()));
            services.AddSingleton<IAdminDataService, MockAdminDataService>();
        }
        return services;
    }
}
