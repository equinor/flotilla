using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Api.Authentication;
using Api.Configurations;
using Api.Controllers;
using Api.Controllers.Models;
using Api.Database.Context;
using Api.Database.Models;
using Api.Services;
using Api.Services.Events;
using Api.Services.Models;
using Api.SignalRHubs;
using Api.Utilities;
using Hangfire;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Identity.Abstractions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Moq;
using Testcontainers.PostgreSql;
using Xunit;

namespace Api.Test.Security
{
    public sealed class DashboardDeviceFixture : IAsyncLifetime
    {
        private const string TenantId = "00000000-0000-0000-0000-000000000001";
        private const string Audience = "00000000-0000-0000-0000-000000000002";
        private const string Issuer = $"https://login.microsoftonline.com/{TenantId}/v2.0";
        private readonly SymmetricSecurityKey signingKey = new(RandomNumberGenerator.GetBytes(32))
        {
            KeyId = "test-key",
        };
        private readonly PostgreSqlContainer database = new PostgreSqlBuilder(
            "postgres:17.10"
        ).Build();

        public sealed class Clock : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

            public override DateTimeOffset GetUtcNow() => Now;
        }

        public Clock Time { get; } = new();
        public IConfiguration Configuration { get; } =
            new ConfigurationBuilder()
                .AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["AzureAd:Instance"] = "https://login.microsoftonline.com",
                        ["AzureAd:TenantId"] = TenantId,
                        ["AzureAd:ClientId"] = Audience,
                        [DashboardDeviceAuthenticationHandler.EnabledKey] = "true",
                        ["DashboardDevices:Sara:BaseUrl"] = "https://sara.test/",
                        ["DashboardDevices:Sara:Scopes:0"] = "api://sara.test/.default",
                        ["DashboardDevices:Pointilla:BaseUrl"] = "https://pointilla.test/",
                        ["DashboardDevices:Pointilla:Scopes:0"] = "api://pointilla.test/.default",
                    }
                )
                .Build();
        private WebApplication application = null!;
        public TestServer Server { get; private set; } = null!;
        public Mock<IDownstreamApi> Downstream { get; } = new(MockBehavior.Strict);
        public List<(string Service, DownstreamApiOptions Options)> AppRequests { get; } = [];

        public async ValueTask InitializeAsync()
        {
            await database.StartAsync();
            var builder = WebApplication.CreateBuilder(
                new WebApplicationOptions { EnvironmentName = "Test" }
            );
            builder.WebHost.UseTestServer();
            var services = builder.Services;
            services.AddSingleton(Configuration);
            services.AddSingleton<TimeProvider>(Time);
            services.AddDbContext<FlotillaDbContext>(options =>
                options.UseNpgsql(database.GetConnectionString())
            );
            services.AddHttpContextAccessor();
            services.AddScoped<IDashboardDeviceService, DashboardDeviceService>();
            services.AddScoped<IAccessRoleService, AccessRoleService>();
            services.AddScoped<IInstallationService, InstallationService>();
            services.AddScoped<IPlantService, PlantService>();
            services.AddScoped<IInspectionAreaService, InspectionAreaService>();
            services.AddScoped<IAreaPolygonService, AreaPolygonService>();
            services.AddScoped<IRobotService, RobotService>();
            services.AddScoped<IMissionDefinitionService, MissionDefinitionService>();
            services.AddScoped<IMissionRunService, MissionRunService>();
            services.AddScoped<IMissionTaskService, MissionTaskService>();
            services.AddScoped<IUserInfoService, UserInfoService>();
            services.AddScoped<IAutoScheduleService, AutoScheduleService>();
            services.AddScoped<IPointillaService, PointillaService>();
            services.AddScoped<IDashboardApiClient, DashboardApiClient>();
            services.AddSingleton(Mock.Of<ISignalRService>());
            services.AddSingleton(Mock.Of<IIsarService>());
            services.AddSingleton(Mock.Of<IErrorHandlingService>());
            services.AddSingleton(Mock.Of<IMissionSchedulingService>());
            services.AddSingleton(Mock.Of<IBackgroundJobClient>());
            services.AddSingleton<EventAggregatorSingletonService>();
            services.AddSingleton<AutoScheduleJobs>();
            services.AddSignalR();
            services.AddExceptionHandler<GlobalExceptionHandler>();
            services
                .AddControllers()
                .AddApplicationPart(typeof(DashboardDeviceController).Assembly);
            services.ConfigureAuthentication(Configuration, builder.Environment);
            services.AddSingleton(Downstream.Object);
            services.PostConfigure<JwtBearerOptions>(
                JwtBearerDefaults.AuthenticationScheme,
                options =>
                {
                    var metadata = new OpenIdConnectConfiguration { Issuer = Issuer };
                    metadata.SigningKeys.Add(signingKey);
                    options.ConfigurationManager =
                        new StaticConfigurationManager<OpenIdConnectConfiguration>(metadata);
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidIssuer = Issuer,
                        ValidAudience = Audience,
                        IssuerSigningKey = signingKey,
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                    };
                }
            );
            services
                .AddAuthorizationBuilder()
                .AddPolicy(Role.Admin, p => p.RequireRole(AccessRoleService.SUPER_ADMIN_ROLE_NAME))
                .AddPolicy(Role.Any, p =>
                    p.RequireAssertion(c =>
                        AccessRoleService.HasAnyInstallationAccess(c.User, AccessMode.Read)
                    )
                )
                .AddPolicy(Role.User, p =>
                    p.RequireAssertion(c =>
                        AccessRoleService.HasAnyInstallationAccess(c.User, AccessMode.Write)
                    )
                )
                .AddFallbackPolicy("Authenticated", p => p.RequireAuthenticatedUser());
            application = builder.Build();
            application.UseExceptionHandler(_ => { });
            application.UseRouting();
            application.UseAuthentication();
            application.UseAuthorization();
            application.MapControllers();
            application.MapHub<SignalRHub>("/hub");
            application.MapDashboardDeviceHub();
            await application.StartAsync();
            Server = application.GetTestServer();
            using var scope = Server.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FlotillaDbContext>();
            await db.Database.MigrateAsync();
            foreach (string code in new[] { "AAA", "BBB" })
            {
                var installation = new Installation { Name = code, InstallationCode = code };
                var plant = new Plant
                {
                    Name = code,
                    PlantCode = code,
                    Installation = installation,
                };
                var area = new InspectionArea
                {
                    Id = $"area-{code}",
                    Name = $"Area {code}",
                    Plant = plant,
                    Installation = installation,
                };
                var robot = new Robot
                {
                    Id = $"robot-{code}",
                    Name = $"Robot {code}",
                    IsarId = code,
                    CurrentInstallation = installation,
                };
                db.Robots.Add(robot);
                db.MissionRuns.Add(
                    new MissionRun
                    {
                        Id = $"run-{code}",
                        MissionId = code,
                        Name = $"Run {code}",
                        InstallationCode = code,
                        InspectionArea = area,
                        Robot = robot,
                        Tasks = [],
                        CreationTime = DateTime.UtcNow,
                    }
                );
                db.MissionDefinitions.Add(
                    new MissionDefinition
                    {
                        Id = $"definition-{code}",
                        Name = $"Definition {code}",
                        InstallationCode = code,
                        InspectionArea = area,
                        Tasks = [],
                    }
                );
            }
            await db.SaveChangesAsync();
        }

        public void SetAppResponse(Func<HttpResponseMessage> response)
        {
            Downstream.Reset();
            AppRequests.Clear();
            Downstream
                .Setup(api =>
                    api.CallApiForAppAsync(
                        It.IsAny<string>(),
                        It.IsAny<Action<DownstreamApiOptions>>(),
                        It.IsAny<HttpContent>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .Callback<string, Action<DownstreamApiOptions>, HttpContent?, CancellationToken>(
                    (service, configure, _, _) =>
                    {
                        var options = new DownstreamApiOptions();
                        configure(options);
                        AppRequests.Add((service, options));
                    }
                )
                .ReturnsAsync(response);
        }

        public HttpClient Client(string? token = null)
        {
            var client = Server.CreateClient();
            if (token is not null)
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                    "Bearer",
                    token
                );
            return client;
        }

        public string UserToken(string role = "Role.Admin") =>
            new JwtSecurityTokenHandler().WriteToken(
                new JwtSecurityToken(
                    Issuer,
                    Audience,
                    [new Claim("roles", role), new Claim("oid", Guid.NewGuid().ToString())],
                    expires: DateTime.UtcNow.AddHours(1),
                    signingCredentials: new SigningCredentials(
                        signingKey,
                        SecurityAlgorithms.HmacSha256
                    )
                )
            );

        public async Task<IssuedDashboardDeviceResponse> Issue()
        {
            using var admin = Client(UserToken());
            using var response = await admin.PostAsJsonAsync(
                "/auth/devices",
                new CreateDashboardDeviceQuery
                {
                    Name = "Control room screen",
                    InstallationCodes = ["aaa", "AAA"],
                    ExpiresAt = Time.Now.AddHours(1),
                },
                TestContext.Current.CancellationToken
            );
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            return (
                await response.Content.ReadFromJsonAsync<IssuedDashboardDeviceResponse>(
                    TestContext.Current.CancellationToken
                )
            )!;
        }

        public async ValueTask DisposeAsync()
        {
            if (application is not null)
                await application.DisposeAsync();
            await database.DisposeAsync();
        }
    }

    public class DashboardDeviceTests(DashboardDeviceFixture fixture)
        : IClassFixture<DashboardDeviceFixture>
    {
        [Fact]
        public async Task IssuedCredentialIsHashedAndOnlyCarriesApprovedReadAccess()
        {
            var issued = await fixture.Issue();
            Assert.Equal(["AAA"], issued.Device.InstallationCodes);
            using var scope = fixture.Server.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FlotillaDbContext>();
            var stored = await db.DashboardDevices.SingleAsync(
                d => d.Id == issued.Device.Id,
                TestContext.Current.CancellationToken
            );
            Assert.NotEqual(issued.Credential, stored.CredentialHash);
            Assert.Equal(64, stored.CredentialHash.Length);

            using var device = fixture.Client(issued.Credential);
            using var response = await device.GetAsync(
                "/auth/devices/me",
                TestContext.Current.CancellationToken
            );
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var roles = await response.Content.ReadFromJsonAsync<UserRoles>(
                TestContext.Current.CancellationToken
            );
            Assert.False(roles.IsAdmin);
            var installation = Assert.Single(roles.InstallationRoles);
            Assert.Equal("AAA", installation.InstallationCode);
            Assert.False(installation.HasWriteAccess);

            using var admin = fixture.Client(fixture.UserToken());
            var listing = await admin.GetStringAsync(
                "/auth/devices",
                TestContext.Current.CancellationToken
            );
            Assert.DoesNotContain(issued.Credential, listing);
            Assert.DoesNotContain(stored.CredentialHash, listing);
            Assert.Equal(
                HttpStatusCode.OK,
                (await admin.GetAsync("/auth/me", TestContext.Current.CancellationToken)).StatusCode
            );
        }

        [Fact]
        public async Task DeviceCredentialCannotAccessOperatorApisOrManageCredentials()
        {
            var issued = await fixture.Issue();
            using var client = fixture.Client(issued.Credential);
            foreach (
                var (method, path) in new[]
                {
                    (HttpMethod.Get, "/auth/me"),
                    (HttpMethod.Get, "/auth/devices"),
                    (HttpMethod.Post, "/auth/devices"),
                    (HttpMethod.Delete, $"/auth/devices/{issued.Device.Id}"),
                    (HttpMethod.Post, "/submit-feedback"),
                    (HttpMethod.Post, "/robots"),
                    (HttpMethod.Put, "/robots/robot-AAA"),
                    (HttpMethod.Patch, "/inspectionAreas/area-AAA/area-polygon"),
                    (HttpMethod.Delete, "/missions/runs/run-AAA"),
                }
            )
            {
                using var request = new HttpRequestMessage(method, path);
                using var response = await client.SendAsync(
                    request,
                    TestContext.Current.CancellationToken
                );
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }

        [Theory]
        [InlineData("/installations")]
        [InlineData("/robots")]
        [InlineData("/robots/installation-code/AAA")]
        [InlineData("/inspectionAreas/installation/AAA")]
        [InlineData("/missions/definitions")]
        [InlineData("/missions/runs")]
        public async Task DeviceDashboardReadsOnlyReturnItsInstallation(string path)
        {
            using var device = fixture.Client((await fixture.Issue()).Credential);
            using var response = await device.GetAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            string json = await response.Content.ReadAsStringAsync(
                TestContext.Current.CancellationToken
            );
            Assert.Contains("AAA", json);
            Assert.DoesNotContain("BBB", json);
        }

        [Theory]
        [InlineData("/robots/robot-BBB", HttpStatusCode.NotFound)]
        [InlineData("/missions/definitions/definition-BBB", HttpStatusCode.NotFound)]
        [InlineData("/missions/runs/run-BBB", HttpStatusCode.NotFound)]
        [InlineData("/pointilla/map/BBB/1", HttpStatusCode.Forbidden)]
        [InlineData("/pointilla/map/tiles/BBB/1/1/1/1", HttpStatusCode.Forbidden)]
        [InlineData(
            "/dashboard/sara/api/inspection-record?InstallationCode=BBB",
            HttpStatusCode.Forbidden
        )]
        [InlineData(
            "/dashboard/sara/api/inspection-record?InstallationCode=A",
            HttpStatusCode.BadRequest
        )]
        [InlineData("/dashboard/sara/api/inspection-record", HttpStatusCode.BadRequest)]
        public async Task DeviceCannotReadOutsideItsScope(string path, HttpStatusCode expected)
        {
            fixture.SetAppResponse(() =>
                throw new InvalidOperationException("Must not call downstream.")
            );
            using var device = fixture.Client((await fixture.Issue()).Credential);
            using var response = await device.GetAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal(expected, response.StatusCode);
            Assert.Empty(fixture.AppRequests);
        }

        [Fact]
        public async Task NormalUsersKeepExistingDashboardReadAccess()
        {
            using var user = fixture.Client(fixture.UserToken("Role.User.BBB"));
            string json = await user.GetStringAsync(
                "/robots",
                TestContext.Current.CancellationToken
            );
            Assert.Contains("BBB", json);
            Assert.DoesNotContain("AAA", json);
        }

        [Fact]
        public async Task SaraScopeComesFromDeviceNotBrowserAndUsesApplicationToken()
        {
            fixture.SetAppResponse(() =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(
                        new { items = new[] { new { installationCode = "AAA" } }, totalCount = 1 }
                    ),
                };
                response.Headers.Add(DashboardInspectionController.ScopeHeader, "AAA");
                return response;
            });
            using var device = fixture.Client((await fixture.Issue()).Credential);
            using var response = await device.GetAsync(
                "/dashboard/sara/api/inspection-record?InstallationCode=AAA&InstallationScope=BBB",
                TestContext.Current.CancellationToken
            );
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var request = Assert.Single(fixture.AppRequests);
            Assert.Equal(DashboardApiClient.Sara, request.Service);
            Assert.Equal("GET", request.Options.HttpMethod);
            Assert.Contains("InstallationScope=AAA", request.Options.RelativePath);
            Assert.DoesNotContain("BBB", request.Options.RelativePath);
            Assert.All(fixture.Downstream.Invocations, call =>
                Assert.Equal("CallApiForAppAsync", call.Method.Name)
            );
        }

        [Theory]
        [InlineData(null, "AAA", HttpStatusCode.OK)]
        [InlineData("BBB", "AAA", HttpStatusCode.OK)]
        [InlineData("AAA", "BBB", HttpStatusCode.OK)]
        [InlineData("AAA", "AAA", HttpStatusCode.Unauthorized)]
        [InlineData("AAA", "AAA", HttpStatusCode.Forbidden)]
        public async Task SaraCannotSilentlyIgnoreScopeOrReturnForeignData(
            string? confirmedScope,
            string recordInstallation,
            HttpStatusCode downstreamStatus
        )
        {
            fixture.SetAppResponse(() =>
            {
                var response = new HttpResponseMessage(downstreamStatus)
                {
                    Content = JsonContent.Create(
                        new
                        {
                            items = new[]
                            {
                                new
                                {
                                    installationCode = recordInstallation,
                                    secret = "must-not-escape",
                                },
                            },
                        }
                    ),
                };
                if (confirmedScope is not null)
                    response.Headers.Add(DashboardInspectionController.ScopeHeader, confirmedScope);
                return response;
            });
            using var device = fixture.Client((await fixture.Issue()).Credential);
            using var response = await device.GetAsync(
                "/dashboard/sara/api/inspection-record?InstallationCode=AAA",
                TestContext.Current.CancellationToken
            );
            Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
            Assert.DoesNotContain(
                "must-not-escape",
                await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)
            );
        }

        [Fact]
        public async Task PointillaUsesApplicationAccessOnlyAfterPlantAuthorization()
        {
            fixture.SetAppResponse(() =>
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { plantCode = "AAA", floorId = 1 }),
                }
            );
            using var device = fixture.Client((await fixture.Issue()).Credential);
            using var response = await device.GetAsync(
                "/pointilla/map/AAA/1",
                TestContext.Current.CancellationToken
            );
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var request = Assert.Single(fixture.AppRequests);
            Assert.Equal(DashboardApiClient.Pointilla, request.Service);
            Assert.Equal("Map/AAA/1", request.Options.RelativePath);
            Assert.All(fixture.Downstream.Invocations, call =>
                Assert.Equal("CallApiForAppAsync", call.Method.Name)
            );
        }

        [Fact]
        public async Task MissingDownstreamConfigurationIsExplicitNotDelegatedFallback()
        {
            string? scope = fixture.Configuration["DashboardDevices:Pointilla:Scopes:0"];
            fixture.Configuration["DashboardDevices:Pointilla:Scopes:0"] = "";
            fixture.SetAppResponse(() =>
                throw new InvalidOperationException("Must not call downstream.")
            );
            try
            {
                using var device = fixture.Client((await fixture.Issue()).Credential);
                using var response = await device.GetAsync(
                    "/pointilla/map/AAA/1",
                    TestContext.Current.CancellationToken
                );
                Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
                Assert.Empty(fixture.AppRequests);
            }
            finally
            {
                fixture.Configuration["DashboardDevices:Pointilla:Scopes:0"] = scope;
            }
        }

        [Theory]
        [InlineData("id/00000000-0000-0000-0000-000000000001")]
        [InlineData("inspection-id/isar-inspection-123")]
        public async Task SaraDetailReadsAlsoReceiveServerDerivedScope(string path)
        {
            fixture.SetAppResponse(() =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { installationCode = "AAA" }),
                };
                response.Headers.Add(DashboardInspectionController.ScopeHeader, "AAA");
                return response;
            });
            using var device = fixture.Client((await fixture.Issue()).Credential);
            using var response = await device.GetAsync(
                $"/dashboard/sara/api/inspection-record/{path}?InstallationScope=BBB",
                TestContext.Current.CancellationToken
            );
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var request = Assert.Single(fixture.AppRequests);
            Assert.Equal(
                $"api/inspection-record/{path}?InstallationScope=AAA",
                request.Options.RelativePath
            );
        }

        [Fact]
        public async Task PointillaCannotReturnAnotherPlantsMap()
        {
            fixture.SetAppResponse(() =>
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { plantCode = "BBB", label = "foreign-map" }),
                }
            );
            using var device = fixture.Client((await fixture.Issue()).Credential);
            using var response = await device.GetAsync(
                "/pointilla/map/AAA/1",
                TestContext.Current.CancellationToken
            );
            Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
            Assert.DoesNotContain(
                "foreign-map",
                await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)
            );
        }

        [Fact]
        public async Task DeviceHubOnlyOffersLongPollingAndReauthenticatesAfterRevocation()
        {
            var issued = await fixture.Issue();
            using var device = fixture.Client(issued.Credential);
            using var negotiate = await device.PostAsync(
                "/hub/device/negotiate?negotiateVersion=1",
                null,
                TestContext.Current.CancellationToken
            );
            Assert.Equal(HttpStatusCode.OK, negotiate.StatusCode);
            using var json = JsonDocument.Parse(
                await negotiate.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)
            );
            Assert.Equal(
                "LongPolling",
                Assert
                    .Single(json.RootElement.GetProperty("availableTransports").EnumerateArray())
                    .GetProperty("transport")
                    .GetString()
            );
            string connectionToken = json.RootElement.GetProperty("connectionToken").GetString()!;
            string pollPath = $"/hub/device?id={Uri.EscapeDataString(connectionToken)}";
            using var initialPoll = await device.GetAsync(
                pollPath,
                TestContext.Current.CancellationToken
            );
            Assert.Equal(HttpStatusCode.OK, initialPoll.StatusCode);

            using var admin = fixture.Client(fixture.UserToken());
            await admin.DeleteAsync(
                $"/auth/devices/{issued.Device.Id}",
                TestContext.Current.CancellationToken
            );
            using var revokedPoll = await device.GetAsync(
                pollPath,
                TestContext.Current.CancellationToken
            );
            Assert.Equal(HttpStatusCode.Unauthorized, revokedPoll.StatusCode);
            using var revokedRead = await device.GetAsync(
                "/robots",
                TestContext.Current.CancellationToken
            );
            Assert.Equal(HttpStatusCode.Unauthorized, revokedRead.StatusCode);

            var active = await fixture.Issue();
            using var anonymous = fixture.Client();
            using var queryToken = await anonymous.PostAsync(
                $"/hub/device/negotiate?access_token={active.Credential}",
                null,
                TestContext.Current.CancellationToken
            );
            Assert.Equal(HttpStatusCode.Unauthorized, queryToken.StatusCode);
        }

        [Fact]
        public async Task RevocationAndExpiryAreCheckedOnEveryRequest()
        {
            var revoked = await fixture.Issue();
            using var device = fixture.Client(revoked.Credential);
            Assert.Equal(
                HttpStatusCode.OK,
                (
                    await device.GetAsync("/auth/devices/me", TestContext.Current.CancellationToken)
                ).StatusCode
            );
            using var admin = fixture.Client(fixture.UserToken());
            Assert.Equal(
                HttpStatusCode.NoContent,
                (
                    await admin.DeleteAsync(
                        $"/auth/devices/{revoked.Device.Id}",
                        TestContext.Current.CancellationToken
                    )
                ).StatusCode
            );
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                (
                    await device.GetAsync("/auth/devices/me", TestContext.Current.CancellationToken)
                ).StatusCode
            );

            var expiring = await fixture.Issue();
            using var expiringDevice = fixture.Client(expiring.Credential);
            var originalTime = fixture.Time.Now;
            try
            {
                fixture.Time.Now = expiring.Device.ExpiresAt;
                Assert.Equal(
                    HttpStatusCode.Unauthorized,
                    (
                        await expiringDevice.GetAsync(
                            "/auth/devices/me",
                            TestContext.Current.CancellationToken
                        )
                    ).StatusCode
                );
            }
            finally
            {
                fixture.Time.Now = originalTime;
            }
        }

        [Fact]
        public async Task DisabledFeatureRejectsCredentialsAndIssuance()
        {
            var issued = await fixture.Issue();
            fixture.Configuration[DashboardDeviceAuthenticationHandler.EnabledKey] = "false";
            try
            {
                using var device = fixture.Client(issued.Credential);
                Assert.Equal(
                    HttpStatusCode.Unauthorized,
                    (
                        await device.GetAsync(
                            "/auth/devices/me",
                            TestContext.Current.CancellationToken
                        )
                    ).StatusCode
                );
                using var admin = fixture.Client(fixture.UserToken());
                using var response = await admin.PostAsJsonAsync(
                    "/auth/devices",
                    new CreateDashboardDeviceQuery
                    {
                        Name = "Disabled",
                        InstallationCodes = ["AAA"],
                        ExpiresAt = fixture.Time.Now.AddHours(1),
                    },
                    TestContext.Current.CancellationToken
                );
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            }
            finally
            {
                fixture.Configuration[DashboardDeviceAuthenticationHandler.EnabledKey] = "true";
            }
        }

        [Theory]
        [InlineData("Role.ReadOnly.AAA")]
        [InlineData("Role.User.AAA")]
        public async Task NonAdministratorsCannotIssueListOrRevokeCredentials(string role)
        {
            using var client = fixture.Client(fixture.UserToken(role));
            Assert.Equal(
                HttpStatusCode.Forbidden,
                (
                    await client.GetAsync("/auth/devices", TestContext.Current.CancellationToken)
                ).StatusCode
            );
            Assert.Equal(
                HttpStatusCode.Forbidden,
                (
                    await client.PostAsJsonAsync(
                        "/auth/devices",
                        new { },
                        TestContext.Current.CancellationToken
                    )
                ).StatusCode
            );
            Assert.Equal(
                HttpStatusCode.Forbidden,
                (
                    await client.DeleteAsync(
                        $"/auth/devices/{Guid.NewGuid()}",
                        TestContext.Current.CancellationToken
                    )
                ).StatusCode
            );
        }

        [Theory]
        [InlineData("AAA", false)]
        [InlineData("ZZZ", true)]
        [InlineData("AAA.Role.Admin", true)]
        public async Task InvalidExpiryOrInstallationCannotIssueCredential(
            string installationCode,
            bool future
        )
        {
            using var admin = fixture.Client(fixture.UserToken());
            using var response = await admin.PostAsJsonAsync(
                "/auth/devices",
                new CreateDashboardDeviceQuery
                {
                    Name = "Invalid screen",
                    InstallationCodes = [installationCode],
                    ExpiresAt = future ? fixture.Time.Now.AddHours(1) : fixture.Time.Now,
                },
                TestContext.Current.CancellationToken
            );
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task OtherTokensAndQueryStringCredentialsAreRejected()
        {
            var issued = await fixture.Issue();
            using var user = fixture.Client(fixture.UserToken());
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                (
                    await user.GetAsync("/auth/devices/me", TestContext.Current.CancellationToken)
                ).StatusCode
            );
            using var unknown = fixture.Client(
                DashboardDeviceService.CredentialPrefix + new string('A', 43)
            );
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                (
                    await unknown.GetAsync(
                        "/auth/devices/me",
                        TestContext.Current.CancellationToken
                    )
                ).StatusCode
            );
            using var malformed = fixture.Client("not-a-device-credential");
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                (
                    await malformed.GetAsync(
                        "/auth/devices/me",
                        TestContext.Current.CancellationToken
                    )
                ).StatusCode
            );
            using var anonymous = fixture.Client();
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                (
                    await anonymous.GetAsync(
                        $"/auth/devices/me?access_token={issued.Credential}",
                        TestContext.Current.CancellationToken
                    )
                ).StatusCode
            );
        }
    }
}
