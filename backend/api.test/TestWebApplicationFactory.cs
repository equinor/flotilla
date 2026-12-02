using System.Collections.Generic;
using System.IO;
using Api.Database.Context;
using Api.Services;
using Api.Test.Database;
using Api.Test.Mocks;
using Hangfire;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace Api.Test
{
    public class TestWebApplicationFactory<TProgram>(string? postgresConnectionString = null)
        : WebApplicationFactory<Program>
        where TProgram : class
    {
        public IConfiguration? Configuration;
        public MockIsarService MockIsarService = new();
        public MockSignalRService MockSignalRService = new();
        public MockTeamsNotificationService MockTeamsNotificationService = new();
        public Mock<IBackgroundJobClient> BackgroundJobs { get; } = new(MockBehavior.Strict);
        private readonly string? postgresConnectionString = postgresConnectionString;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            string projectDir = Directory.GetCurrentDirectory();
            string configPath = Path.Combine(projectDir, "appsettings.Test.json");
            string configPathDefault = Path.Combine(projectDir, "appsettings.json");
            Configuration = new ConfigurationBuilder()
                .AddJsonFile(configPath)
                .AddJsonFile(configPathDefault)
                .Build();
            builder.UseEnvironment("Test");
            builder.ConfigureAppConfiguration(
                (context, config) =>
                {
                    config.AddJsonFile(configPath).AddEnvironmentVariables();
                }
            );
            builder.ConfigureTestServices(services =>
            {
                if (postgresConnectionString != null)
                {
                    services.AddDbContext<FlotillaDbContext>(
                        options => options.UseNpgsql(postgresConnectionString, o =>
                            {
                                o.UseQuerySplittingBehavior(QuerySplittingBehavior.SingleQuery);
                                o.EnableRetryOnFailure();
                            }),
                        ServiceLifetime.Scoped
                    );
                }

                services.AddScoped<IAccessRoleService, AccessRoleService>();
                services.AddSingleton(BackgroundJobs.Object);
                services.AddScoped<IIsarService, MockIsarService>(_ => MockIsarService);
                services.AddSingleton<ISignalRService, MockSignalRService>(_ => MockSignalRService);
                services.AddSingleton<ITeamsNotificationService, MockTeamsNotificationService>(_ =>
                    MockTeamsNotificationService
                );
                services.AddScoped<DatabaseUtilities>();
                services.AddSingleton<IHttpContextAccessor, MockHttpContextAccessor>();
                services
                    .AddAuthorizationBuilder()
                    .AddFallbackPolicy(TestAuthHandler.AuthenticationScheme, policy =>
                        policy.RequireAuthenticatedUser()
                    );
                services
                    .AddAuthentication(options =>
                    {
                        options.DefaultAuthenticateScheme = TestAuthHandler.AuthenticationScheme;
                        options.DefaultChallengeScheme = TestAuthHandler.AuthenticationScheme;
                    })
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(
                        TestAuthHandler.AuthenticationScheme,
                        options => { }
                    );
                services.Configure<JwtBearerOptions>(
                    JwtBearerDefaults.AuthenticationScheme,
                    options => options.ForwardAuthenticate = TestAuthHandler.AuthenticationScheme
                );
            });
        }
    }
}
