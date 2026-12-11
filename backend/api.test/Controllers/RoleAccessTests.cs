using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Api.Controllers.Models;
using Api.Database.Models;
using Api.Test.Database;
using Api.Test.Mocks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Xunit;

namespace Api.Test.Controllers
{
    public class RoleAccessTests : IAsyncLifetime
    {
        public required DatabaseUtilities DatabaseUtilities;
        public required PostgreSqlContainer Container;
        public required HttpClient Client;
        public required JsonSerializerOptions SerializerOptions;
        public required MockHttpContextAccessor HttpContextAccessor;

        public async ValueTask InitializeAsync()
        {
            (Container, string connectionString, var connection) =
                await TestSetupHelpers.ConfigurePostgreSqlDatabase();
            var factory = TestSetupHelpers.ConfigureWebApplicationFactory(
                postgreSqlConnectionString: connectionString
            );
            var serviceProvider = TestSetupHelpers.ConfigureServiceProvider(factory);

            Client = TestSetupHelpers.ConfigureHttpClient(factory);
            SerializerOptions = TestSetupHelpers.ConfigureJsonSerializerOptions();
            HttpContextAccessor = (MockHttpContextAccessor)
                serviceProvider.GetService<IHttpContextAccessor>()!;

            DatabaseUtilities = serviceProvider.GetRequiredService<DatabaseUtilities>();
        }

        public ValueTask DisposeAsync()
        {
            GC.SuppressFinalize(this);
            return ValueTask.CompletedTask;
        }

        [Fact]
        public async Task CheckThatRequestingPlantsWithUnauthorizedUserFails()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation(installationCode: "INS");
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);

            // Restrict ourselves to a user with access
            HttpContextAccessor.SetHttpContextRoles([$"Role.User.{installation.InstallationCode}"]);

            // Act
            string getPlantUrl =
                $"/installations/{installation.InstallationCode}/plants/{plant.Id}";
            var plantResponse = await Client.GetAsync(
                getPlantUrl,
                TestContext.Current.CancellationToken
            );

            // Restrict ourselves to a user without access
            HttpContextAccessor.SetHttpContextRoles(["Role.User.NON"]);

            // Act
            var samePlantResponse = await Client.GetAsync(
                getPlantUrl,
                TestContext.Current.CancellationToken
            );

            // Assert
            Assert.True(plantResponse.IsSuccessStatusCode);
            Assert.Equal(System.Net.HttpStatusCode.Forbidden, samePlantResponse.StatusCode);
        }

        [Fact]
        public async Task CheckThatReadOnlyUserCannotUpdateInspectionAreaPolygon()
        {
            var installation = await DatabaseUtilities.NewInstallation(installationCode: "INS");
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            var inspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode
            );
            HttpContextAccessor.SetHttpContextRoles([
                $"Role.ReadOnly.{installation.InstallationCode}",
            ]);

            var response = await Client.PatchAsync(
                $"/installations/{installation.InstallationCode}/inspectionAreas/{inspectionArea.Id}/area-polygon",
                new StringContent("{}", null, "application/json"),
                TestContext.Current.CancellationToken
            );

            Assert.Equal(System.Net.HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task CheckThatPlantFromAnotherInstallationIsNotFoundOnScopedRoute()
        {
            var installation = await DatabaseUtilities.NewInstallation(installationCode: "INS");
            var otherInstallation = await DatabaseUtilities.NewInstallation(
                installationCode: "OTH"
            );
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);

            var response = await Client.GetAsync(
                $"/installations/{otherInstallation.InstallationCode}/plants/{plant.Id}",
                TestContext.Current.CancellationToken
            );

            Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        }

        [Fact]
        public async Task CheckThatUserWithAccessToBothInstallationsCannotReadPlantThroughOtherInstallationRoute()
        {
            var installation = await DatabaseUtilities.NewInstallation(installationCode: "INS");
            var otherInstallation = await DatabaseUtilities.NewInstallation(
                installationCode: "OTH"
            );
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            HttpContextAccessor.SetHttpContextRoles(["Role.User.INS", "Role.User.OTH"]);

            var response = await Client.GetAsync(
                $"/installations/{otherInstallation.InstallationCode}/plants/{plant.Id}",
                TestContext.Current.CancellationToken
            );

            Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        }

        [Fact]
        public async Task CheckThatPointillaMapForPlantInAnotherInstallationIsNotFound()
        {
            var installation = await DatabaseUtilities.NewInstallation(installationCode: "INS");
            var otherInstallation = await DatabaseUtilities.NewInstallation(
                installationCode: "OTH"
            );
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);

            var response = await Client.GetAsync(
                $"/installations/{otherInstallation.InstallationCode}/pointilla/map/{plant.PlantCode}/floor",
                TestContext.Current.CancellationToken
            );

            Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        }

        [Fact]
        public async Task CheckThatCreatingPlantForAnotherInstallationThanRouteIsNotFound()
        {
            var installation = await DatabaseUtilities.NewInstallation(installationCode: "INS");
            var otherInstallation = await DatabaseUtilities.NewInstallation(
                installationCode: "OTH"
            );
            var query = new CreatePlantQuery
            {
                InstallationCode = otherInstallation.InstallationCode,
                PlantCode = "plantCode",
                Name = "plant",
            };

            var response = await Client.PostAsync(
                $"/installations/{installation.InstallationCode}/plants",
                new StringContent(JsonSerializer.Serialize(query), null, "application/json"),
                TestContext.Current.CancellationToken
            );

            Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        }
    }
}
