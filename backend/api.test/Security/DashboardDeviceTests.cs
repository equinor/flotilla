using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Api.Authentication;
using Api.Configurations;
using Api.Controllers;
using Api.Controllers.Models;
using Api.Database.Context;
using Api.Database.Models;
using Api.Services;
using Api.Services.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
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
                    }
                )
                .Build();
        private WebApplication application = null!;
        public TestServer Server { get; private set; } = null!;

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
            services
                .AddControllers()
                .AddApplicationPart(typeof(DashboardDeviceController).Assembly);
            services.ConfigureAuthentication(Configuration, builder.Environment);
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
                .AddFallbackPolicy("Authenticated", p => p.RequireAuthenticatedUser());
            application = builder.Build();
            application.UseRouting();
            application.UseAuthentication();
            application.UseAuthorization();
            application.MapControllers();
            await application.StartAsync();
            Server = application.GetTestServer();
            using var scope = Server.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FlotillaDbContext>();
            await db.Database.MigrateAsync();
            db.Installations.AddRange(
                new Installation { Name = "First installation", InstallationCode = "AAA" },
                new Installation { Name = "Second installation", InstallationCode = "BBB" }
            );
            await db.SaveChangesAsync();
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
        public async Task DeviceCredentialCannotAccessExistingApisOrManageCredentials()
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
