using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Evently.Api.UnitTests.OpenApi;

public sealed class OpenApiWebApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = "Host=127.0.0.1;Port=5432;Database=evently_contract;Username=postgres;Password=postgres",
                ["ConnectionStrings:Cache"] = "127.0.0.1:6379,abortConnect=false,connectTimeout=100",
                ["KeyCloak:HealthUrl"] = "http://127.0.0.1:18080/health/",
                ["Database:ApplyMigrationsOnStartup"] = "false",
                ["MessageBroker:Transport"] = "InMemory"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            // Prevent background Quartz / MassTransit hosted services from attempting external connections during contract tests.
            services.RemoveAll<IHostedService>();
        });
    }
}
