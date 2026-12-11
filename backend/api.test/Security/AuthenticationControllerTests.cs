using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Api.Controllers.Models;
using Api.Services;
using Api.Test.Database;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Api.Test.Security
{
    public class ProtectedEndpointsTests : IAsyncLifetime
    {
        public required DatabaseUtilities DatabaseUtilities;
        public required HttpClient Client;
        public required EndpointDataSource DataSource;

        public async ValueTask InitializeAsync()
        {
            (_, string connectionString, _) = await TestSetupHelpers.ConfigurePostgreSqlDatabase();

            var factory = TestSetupHelpers.ConfigureUnauthenticatedWebApplicationFactory(
                postgreSqlConnectionString: connectionString
            );

            Client = TestSetupHelpers.ConfigureUnauthenticatedHttpClient(factory);

            using var scope = factory.Services.CreateScope();
            DataSource = scope.ServiceProvider.GetRequiredService<EndpointDataSource>();

            DatabaseUtilities = scope.ServiceProvider.GetRequiredService<DatabaseUtilities>();
        }

        public ValueTask DisposeAsync()
        {
            GC.SuppressFinalize(this);
            return ValueTask.CompletedTask;
        }

        private static string ReplaceRouteParamsWithDefaults(string route)
        {
            return route
                .Replace("{id}", "1")
                .Replace("{installationCode}", "TEST")
                .Replace("{plantId}", "1")
                .Replace("{missionId}", "1")
                .Replace("{userId}", "1")
                .Replace("{*path}", "test")
                .Replace("{**slug}", "test")
                .Replace("{", "")
                .Replace("}", "");
        }

        private IEnumerable<(string, string)> GetProtectedRoutes()
        {
            var routes = new List<(string, string)>();

            foreach (var endpoint in DataSource.Endpoints.OfType<RouteEndpoint>())
            {
                var metadata = endpoint.Metadata;

                if (metadata.OfType<IAllowAnonymous>().Any())
                    continue;

                var methods = metadata.OfType<HttpMethodMetadata>().FirstOrDefault()?.HttpMethods
                    ?? [];
                var route = endpoint.RoutePattern.RawText ?? string.Empty;
                var path = ReplaceRouteParamsWithDefaults(route);

                foreach (var method in methods)
                    routes.Add((method.ToUpperInvariant(), path));
            }

            return routes.Distinct();
        }

        [Fact]
        public void AllEndpointsShouldRequireAuthorization()
        {
            foreach (var endpoint in DataSource.Endpoints.OfType<RouteEndpoint>())
            {
                var metadata = endpoint.Metadata;
                var hasAllowAnonymous = metadata.OfType<IAllowAnonymous>().Any();
                var hasAuthorize = metadata.OfType<IAuthorizeData>().Any();

                var route = endpoint.RoutePattern.RawText ?? "UNKNOWN";
                var isWhitelisted =
                    route.Contains("health") || route.Contains("login") || route.Contains("hub");

                if (!hasAuthorize && !hasAllowAnonymous && !isWhitelisted)
                    Assert.Fail(
                        $"Endpoint '{route}' is not protected with [Authorize] or [AllowAnonymous]"
                    );
            }
        }

        private static readonly HashSet<(
            string Method,
            string Route
        )> InstallationIndependentEndpoints =
        [
            ("GET", "auth/me"),
            ("POST", "submit-feedback"),
            ("GET", "installations"),
        ];

        private static readonly HashSet<(string Method, string Route)> LegacyPointillaEndpoints =
        [
            ("GET", "media-stream/{id}"),
            ("GET", "robots/installation-code/{installationCode}"),
            ("GET", "inspectionAreas/installation/{installationCode}"),
            ("PATCH", "inspectionAreas/{inspectionAreaId}/area-polygon"),
            ("GET", "exclusionAreas/installation/{installationCode}"),
            ("PATCH", "exclusionAreas/{exclusionAreaId}/area-polygon"),
            ("POST", "exclusionAreas"),
            ("DELETE", "exclusionAreas/{id}"),
            ("GET", "missions/definitions/installation/{installationCode}"),
            ("GET", "missions/definitions/{id}"),
            ("PATCH", "missions/definitions/{id}"),
            ("DELETE", "missions/definitions/{id}"),
            ("POST", "missions/definitions"),
            ("GET", "missions/runs"),
            ("GET", "missions/runs/{id}"),
            ("POST", "missions/schedule/{missionDefinitionId}"),
        ];

        private IEnumerable<(
            string Method,
            string Route,
            List<string?> Policies,
            bool IsScoped
        )> GetAuthorizedEndpoints()
        {
            foreach (var endpoint in DataSource.Endpoints.OfType<RouteEndpoint>())
            {
                var policies = endpoint
                    .Metadata.OfType<IAuthorizeData>()
                    .Select(a => a.Policy)
                    .ToList();
                if (policies.Count == 0)
                    continue;

                var route = endpoint.RoutePattern.RawText ?? string.Empty;
                var isScoped =
                    endpoint.RoutePattern.GetParameter(
                        AccessRoleService.INSTALLATION_CODE_ROUTE_KEY
                    )
                    is not null;
                var methods = endpoint
                    .Metadata.OfType<HttpMethodMetadata>()
                    .FirstOrDefault()
                    ?.HttpMethods
                    ?? [];
                Assert.True(methods.Count > 0, $"Endpoint '{route}' has no HTTP method");

                foreach (var method in methods)
                    yield return (method, route, policies, isScoped);
            }
        }

        [Fact]
        public void EndpointsAreAdminOnlyOrScopedToOneInstallation()
        {
            foreach (var (method, route, policies, isScoped) in GetAuthorizedEndpoints())
            {
                if (policies.Contains(Role.Admin))
                    continue;

                if (isScoped)
                {
                    Assert.True(
                        policies.Contains(Role.User)
                            || (method == "GET" && policies.Contains(Role.Any)),
                        $"Endpoint '{method} {route}' must require {Role.User}, or {Role.Any} for GET"
                    );
                    continue;
                }

                Assert.True(
                    InstallationIndependentEndpoints.Contains((method, route))
                        || LegacyPointillaEndpoints.Contains((method, route)),
                    $"Endpoint '{method} {route}' must be admin only or have {{installationCode}} in the route"
                );
            }
        }

        [Fact]
        public void LegacyPointillaEndpointsAreStillAvailable()
        {
            var endpoints = GetAuthorizedEndpoints().Select(e => (e.Method, e.Route)).ToHashSet();

            Assert.Subset(endpoints, LegacyPointillaEndpoints);
        }

        [Fact]
        public async Task EndpointsShouldReturn403r401forUnauthorizedRequests()
        {
            var testRoutes = GetProtectedRoutes();

            foreach (var (method, url) in testRoutes)
            {
                var request = new HttpRequestMessage(new HttpMethod(method), url);
                var response = await Client.SendAsync(
                    request,
                    TestContext.Current.CancellationToken
                );

                Assert.True(
                    response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized,
                    $"Expected 403/401 for {method} {url}, but got {response.StatusCode}"
                );
            }
        }
    }
}
