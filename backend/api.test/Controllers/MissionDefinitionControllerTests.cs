using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Api.Controllers.Models;
using Api.Database.Models;
using Api.Services;
using Api.Test.Database;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Xunit;

namespace Api.Test.Controllers
{
    public class MissionDefinitionControllerTests : IAsyncLifetime
    {
        public required DatabaseUtilities DatabaseUtilities;
        public required PostgreSqlContainer Container;
        public required HttpClient Client;
        public required JsonSerializerOptions SerializerOptions;

        public required IMissionDefinitionService MissionDefinitionService;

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

            DatabaseUtilities = serviceProvider.GetRequiredService<DatabaseUtilities>();

            MissionDefinitionService =
                serviceProvider.GetRequiredService<IMissionDefinitionService>();
        }

        public async ValueTask DisposeAsync()
        {
            GC.SuppressFinalize(this);
            await Task.CompletedTask;
        }

        [Fact]
        public async Task CheckThatListAllMissionDefinitionsEndpointReturnsSuccess()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            var inspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode
            );

            var task = new TaskDefinition(
                new TaskQuery
                {
                    TagId = "test",
                    TargetPosition = new Position(),
                    SensorType = SensorType.Image,
                    AnalysisTypes = [AnalysisType.Fencilla],
                    RobotPose = new Pose(11, 11, 11, 0, 0, 0, 1),
                },
                1
            );
            var missionDefinition = new MissionDefinition
            {
                Tasks = [task],
                InstallationCode = installation.InstallationCode,
                Name = "Test Mission Definition",
                InspectionArea = inspectionArea,
                IsDeprecated = false,
            };

            _ = await MissionDefinitionService.Create(missionDefinition);

            // Act
            var response = await Client.GetAsync(
                $"installations/{installation.InstallationCode}/missions/definitions",
                TestContext.Current.CancellationToken
            );

            // Assert
            var missionDefinitions = await response.Content.ReadFromJsonAsync<
                IEnumerable<MissionDefinitionResponse>
            >(SerializerOptions, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Single(missionDefinitions!);
        }

        [Fact]
        public async Task CheckThatListAllMissionDefinitionsSucceedWhenThereAreNoMissionDefinitions()
        {
            var response = await Client.GetAsync(
                "installations/InstCode/missions/definitions",
                TestContext.Current.CancellationToken
            );

            var missionDefinitions = await response.Content.ReadFromJsonAsync<
                List<MissionDefinitionResponse>
            >(SerializerOptions, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Empty(missionDefinitions!);
        }

        [Theory]
        [InlineData(null)]
        [InlineData(false)]
        [InlineData(true)]
        public async Task CheckThatCreateMissionPersistsIsAdHoc(bool? isAdHoc)
        {
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            _ = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode,
                areaPolygon: new AreaPolygon
                {
                    ZMin = 0,
                    ZMax = 10,
                    Positions =
                    [
                        new PolygonPoint { X = 0, Y = 0 },
                        new PolygonPoint { X = 0, Y = 10 },
                        new PolygonPoint { X = 10, Y = 10 },
                        new PolygonPoint { X = 10, Y = 0 },
                    ],
                }
            );
            var query = new Dictionary<string, object>
            {
                ["installationCode"] = installation.InstallationCode,
                ["name"] = "Test mission",
                ["tasks"] = new List<TaskQuery>
                {
                    new()
                    {
                        TagId = "test",
                        TargetPosition = new Position(1, 1, 1),
                        SensorType = SensorType.Image,
                        AnalysisTypes = [AnalysisType.Fencilla],
                        RobotPose = new Pose(1, 1, 1, 0, 0, 0, 1),
                    },
                },
            };
            if (isAdHoc.HasValue)
                query["isAdHoc"] = isAdHoc.Value;

            var response = await Client.PostAsJsonAsync(
                $"installations/{installation.InstallationCode}/missions/definitions",
                query,
                TestContext.Current.CancellationToken
            );

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var created = await response.Content.ReadFromJsonAsync<MissionDefinition>(
                SerializerOptions,
                TestContext.Current.CancellationToken
            );
            Assert.NotNull(created);
            Assert.Equal(isAdHoc ?? false, created.IsAdHoc);

            var saved = await MissionDefinitionService.ReadById(created.Id);
            Assert.NotNull(saved);
            Assert.Equal(isAdHoc ?? false, saved.IsAdHoc);

            var definition = await Client.GetFromJsonAsync<MissionDefinitionResponse>(
                $"installations/{installation.InstallationCode}/missions/definitions/{created.Id}",
                SerializerOptions,
                TestContext.Current.CancellationToken
            );
            Assert.NotNull(definition);
            Assert.Equal(isAdHoc ?? false, definition.IsAdHoc);

            var definitions = await Client.GetFromJsonAsync<List<MissionDefinitionResponse>>(
                $"installations/{installation.InstallationCode}/missions/definitions",
                SerializerOptions,
                TestContext.Current.CancellationToken
            );
            Assert.Equal(isAdHoc ?? false, Assert.Single(definitions!).IsAdHoc);
        }

        private static Dictionary<string, object> TaskPayload(object? sensorType)
        {
            var task = new Dictionary<string, object>
            {
                ["tagId"] = "test",
                ["targetPosition"] = new Position(1, 1, 1),
                ["analysisTypes"] = new[] { AnalysisType.Fencilla.ToString() },
                ["robotPose"] = new Pose(1, 1, 1, 0, 0, 0, 1),
            };
            if (sensorType is not null)
                task["sensorType"] = sensorType;
            return task;
        }

        [Theory]
        [InlineData(null)]
        [InlineData(0)]
        [InlineData(99)]
        [InlineData("NotASensorType")]
        public async Task CheckThatCreateMissionRejectsMissingOrInvalidSensorType(
            object? sensorType
        )
        {
            var query = new Dictionary<string, object>
            {
                ["installationCode"] = "InstCode",
                ["name"] = "Test mission",
                ["tasks"] = new[] { TaskPayload(sensorType) },
            };

            var response = await Client.PostAsJsonAsync(
                "installations/InstCode/missions/definitions",
                query,
                TestContext.Current.CancellationToken
            );

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync(
                TestContext.Current.CancellationToken
            );
            Assert.Contains("sensortype", body, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData(null)]
        [InlineData(0)]
        [InlineData(99)]
        [InlineData("NotASensorType")]
        public async Task CheckThatUpdateMissionRejectsMissingOrInvalidSensorType(
            object? sensorType
        )
        {
            var query = new Dictionary<string, object>
            {
                ["tasks"] = new[] { TaskPayload(sensorType) },
            };

            var response = await Client.PatchAsJsonAsync(
                "installations/InstCode/missions/definitions/some-id",
                query,
                TestContext.Current.CancellationToken
            );

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync(
                TestContext.Current.CancellationToken
            );
            Assert.Contains("sensortype", body, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task CheckThatUpdateMissionSucceedsForValidInspectionArea()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            var inspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode,
                areaPolygon: new AreaPolygon
                {
                    ZMin = -10,
                    ZMax = 10,
                    Positions =
                    [
                        new PolygonPoint { X = 0, Y = 0 },
                        new PolygonPoint { X = 0, Y = 10 },
                        new PolygonPoint { X = 10, Y = 10 },
                        new PolygonPoint { X = 10, Y = 0 },
                    ],
                }
            );
            var missionDefinition = await DatabaseUtilities.NewMissionDefinition(
                id: null,
                installationCode: installation.InstallationCode,
                inspectionArea,
                tasks:
                [
                    new TaskDefinition(
                        new TaskQuery
                        {
                            TagId = "existing-task",
                            TargetPosition = new Position(),
                            SensorType = SensorType.Image,
                            AnalysisTypes = [AnalysisType.Fencilla],
                            RobotPose = new Pose(),
                        },
                        1
                    ),
                ],
                writeToDatabase: true
            );
            var query = new UpdateMissionDefinitionQuery
            {
                Tasks =
                [
                    new TaskQuery
                    {
                        TagId = "task-with-valid-inspection-area",
                        TargetPosition = new Position(10, 10, 10),
                        SensorType = SensorType.Image,
                        AnalysisTypes = [AnalysisType.Fencilla],
                        RobotPose = new Pose(1, 1, 1, 0, 0, 0, 1),
                    },
                ],
            };

            // Act
            var response = await Client.PatchAsJsonAsync(
                $"installations/{installation.InstallationCode}/missions/definitions/{missionDefinition.Id}",
                query,
                TestContext.Current.CancellationToken
            );

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        [Fact]
        public async Task CheckThatUpdateMissionSucceedsForChangedInspectionArea()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            var inspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode,
                areaPolygon: new AreaPolygon
                {
                    ZMin = 0,
                    ZMax = 1,
                    Positions =
                    [
                        new PolygonPoint { X = 0, Y = 0 },
                        new PolygonPoint { X = 0, Y = 1 },
                        new PolygonPoint { X = 1, Y = 1 },
                        new PolygonPoint { X = 1, Y = 0 },
                    ],
                }
            );
            var nextInspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode,
                inspectionAreaName: "next-inspection-area",
                areaPolygon: new AreaPolygon
                {
                    ZMin = 10,
                    ZMax = 20,
                    Positions =
                    [
                        new PolygonPoint { X = 0, Y = 0 },
                        new PolygonPoint { X = 0, Y = 1 },
                        new PolygonPoint { X = 1, Y = 1 },
                        new PolygonPoint { X = 1, Y = 0 },
                    ],
                }
            );
            var missionDefinition = await DatabaseUtilities.NewMissionDefinition(
                id: null,
                installationCode: installation.InstallationCode,
                inspectionArea,
                tasks:
                [
                    new TaskDefinition(
                        new TaskQuery
                        {
                            TagId = "existing-task",
                            TargetPosition = new Position(),
                            SensorType = SensorType.Image,
                            AnalysisTypes = [AnalysisType.Fencilla],
                            RobotPose = new Pose(),
                        },
                        1
                    ),
                ],
                writeToDatabase: true
            );
            var query = new UpdateMissionDefinitionQuery
            {
                Tasks =
                [
                    new TaskQuery
                    {
                        TagId = "in-next-inspection-area",
                        TargetPosition = new Position(10, 10, 10),
                        SensorType = SensorType.Image,
                        AnalysisTypes = [AnalysisType.Fencilla],
                        RobotPose = new Pose(0, 0, 15, 0, 0, 0, 1),
                    },
                ],
            };

            // Act
            var response = await Client.PatchAsJsonAsync(
                $"installations/{installation.InstallationCode}/missions/definitions/{missionDefinition.Id}",
                query,
                TestContext.Current.CancellationToken
            );

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        [Fact]
        public async Task CheckThatUpdateMissionFailsForInvalidInspectionArea()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            var inspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode,
                areaPolygon: new AreaPolygon
                {
                    ZMin = 0,
                    ZMax = 1,
                    Positions =
                    [
                        new PolygonPoint { X = 0, Y = 0 },
                        new PolygonPoint { X = 0, Y = 1 },
                        new PolygonPoint { X = 1, Y = 1 },
                        new PolygonPoint { X = 1, Y = 0 },
                    ],
                }
            );
            var missionDefinition = await DatabaseUtilities.NewMissionDefinition(
                id: null,
                installationCode: installation.InstallationCode,
                inspectionArea,
                tasks:
                [
                    new TaskDefinition(
                        new TaskQuery
                        {
                            TagId = "existing-task",
                            TargetPosition = new Position(),
                            SensorType = SensorType.Image,
                            AnalysisTypes = [AnalysisType.Fencilla],
                            RobotPose = new Pose(),
                        },
                        1
                    ),
                ],
                writeToDatabase: true
            );
            var query = new UpdateMissionDefinitionQuery
            {
                Tasks =
                [
                    new TaskQuery
                    {
                        TagId = "missing-inspection-area",
                        TargetPosition = new Position(10, 10, 10),
                        SensorType = SensorType.Image,
                        AnalysisTypes = [AnalysisType.Fencilla],
                        RobotPose = new Pose(10, 10, 10, 0, 0, 0, 1),
                    },
                ],
            };

            // Act
            var response = await Client.PatchAsJsonAsync(
                $"installations/{installation.InstallationCode}/missions/definitions/{missionDefinition.Id}",
                query,
                TestContext.Current.CancellationToken
            );

            // Assert
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task CheckThatCreateMissionFailsForRoiOutsideAcousticCameraRoiBounds()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            _ = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode,
                areaPolygon: new AreaPolygon
                {
                    ZMin = 0,
                    ZMax = 10,
                    Positions =
                    [
                        new PolygonPoint { X = 0, Y = 0 },
                        new PolygonPoint { X = 0, Y = 10 },
                        new PolygonPoint { X = 10, Y = 10 },
                        new PolygonPoint { X = 10, Y = 0 },
                    ],
                }
            );
            var query = new Dictionary<string, object>
            {
                ["installationCode"] = installation.InstallationCode,
                ["name"] = "Test mission",
                ["tasks"] = new List<TaskQuery>
                {
                    new()
                    {
                        TagId = "test",
                        TargetPosition = new Position(1, 1, 1),
                        SensorType = SensorType.AcousticMeasurement,
                        AnalysisTypes = [AnalysisType.Fencilla],
                        RobotPose = new Pose(1, 1, 1, 0, 0, 0, 1),
                        AcousticInspectionMetadata = new AcousticInspectionMetadata(
                            100f,
                            200f,
                            3.0f,
                            AcousticDetectionType.Leak
                        )
                        {
                            // Well outside the configured bounds
                            Roi = new Roi(10, 10, 10, 10),
                        },
                    },
                },
            };

            // Act
            var response = await Client.PostAsJsonAsync(
                $"installations/{installation.InstallationCode}/missions/definitions",
                query,
                TestContext.Current.CancellationToken
            );

            // Assert
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task CheckThatCreateMissionFailsWhenOnlyOneRoiAxisIsOutsideAcousticCameraRoiBounds()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            _ = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode,
                areaPolygon: new AreaPolygon
                {
                    ZMin = 0,
                    ZMax = 10,
                    Positions =
                    [
                        new PolygonPoint { X = 0, Y = 0 },
                        new PolygonPoint { X = 0, Y = 10 },
                        new PolygonPoint { X = 10, Y = 10 },
                        new PolygonPoint { X = 10, Y = 0 },
                    ],
                }
            );
            var query = new Dictionary<string, object>
            {
                ["installationCode"] = installation.InstallationCode,
                ["name"] = "Test mission",
                ["tasks"] = new List<TaskQuery>
                {
                    new()
                    {
                        TagId = "test",
                        TargetPosition = new Position(1, 1, 1),
                        SensorType = SensorType.AcousticMeasurement,
                        AnalysisTypes = [AnalysisType.Fencilla],
                        RobotPose = new Pose(1, 1, 1, 0, 0, 0, 1),
                        AcousticInspectionMetadata = new AcousticInspectionMetadata(
                            100f,
                            200f,
                            3.0f,
                            AcousticDetectionType.Leak
                        )
                        {
                            // X is within the bounds, but Y is well outside it
                            Roi = new Roi(2000, 100, 100, 10),
                        },
                    },
                },
            };

            // Act
            var response = await Client.PostAsJsonAsync(
                $"installations/{installation.InstallationCode}/missions/definitions",
                query,
                TestContext.Current.CancellationToken
            );

            // Assert
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task CheckThatCreateMissionSucceedsForRoiInsideAcousticCameraRoiBounds()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            _ = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode,
                areaPolygon: new AreaPolygon
                {
                    ZMin = 0,
                    ZMax = 10,
                    Positions =
                    [
                        new PolygonPoint { X = 0, Y = 0 },
                        new PolygonPoint { X = 0, Y = 10 },
                        new PolygonPoint { X = 10, Y = 10 },
                        new PolygonPoint { X = 10, Y = 0 },
                    ],
                }
            );
            var query = new Dictionary<string, object>
            {
                ["installationCode"] = installation.InstallationCode,
                ["name"] = "Test mission",
                ["tasks"] = new List<TaskQuery>
                {
                    new()
                    {
                        TagId = "test",
                        TargetPosition = new Position(1, 1, 1),
                        SensorType = SensorType.AcousticMeasurement,
                        AnalysisTypes = [AnalysisType.Fencilla],
                        RobotPose = new Pose(1, 1, 1, 0, 0, 0, 1),
                        AcousticInspectionMetadata = new AcousticInspectionMetadata(
                            100f,
                            200f,
                            3.0f,
                            AcousticDetectionType.Leak
                        )
                        {
                            // Comfortably inside the configured bounds
                            Roi = new Roi(2000, 3000, 100, 100),
                        },
                    },
                },
            };

            // Act
            var response = await Client.PostAsJsonAsync(
                $"installations/{installation.InstallationCode}/missions/definitions",
                query,
                TestContext.Current.CancellationToken
            );

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        [Fact]
        public async Task CheckThatUpdateMissionFailsForRoiOutsideAcousticCameraRoiBounds()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            var inspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode,
                areaPolygon: new AreaPolygon
                {
                    ZMin = 0,
                    ZMax = 10,
                    Positions =
                    [
                        new PolygonPoint { X = 0, Y = 0 },
                        new PolygonPoint { X = 0, Y = 10 },
                        new PolygonPoint { X = 10, Y = 10 },
                        new PolygonPoint { X = 10, Y = 0 },
                    ],
                }
            );
            var missionDefinition = await DatabaseUtilities.NewMissionDefinition(
                id: null,
                installationCode: installation.InstallationCode,
                inspectionArea,
                tasks:
                [
                    new TaskDefinition(
                        new TaskQuery
                        {
                            TagId = "existing-task",
                            TargetPosition = new Position(),
                            SensorType = SensorType.Image,
                            AnalysisTypes = [AnalysisType.Fencilla],
                            RobotPose = new Pose(),
                        },
                        1
                    ),
                ],
                writeToDatabase: true
            );
            var query = new UpdateMissionDefinitionQuery
            {
                Tasks =
                [
                    new TaskQuery
                    {
                        TagId = "task-with-invalid-roi",
                        TargetPosition = new Position(1, 1, 1),
                        SensorType = SensorType.AcousticMeasurement,
                        AnalysisTypes = [AnalysisType.Fencilla],
                        RobotPose = new Pose(1, 1, 1, 0, 0, 0, 1),
                        AcousticInspectionMetadata = new AcousticInspectionMetadata(
                            100f,
                            200f,
                            3.0f,
                            AcousticDetectionType.Leak
                        )
                        {
                            // Well outside the configured bounds
                            Roi = new Roi(10, 10, 10, 10),
                        },
                    },
                ],
            };

            // Act
            var response = await Client.PatchAsJsonAsync(
                $"installations/{installation.InstallationCode}/missions/definitions/{missionDefinition.Id}",
                query,
                TestContext.Current.CancellationToken
            );

            // Assert
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }
}
