using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Api.Database.Context;
using Api.Database.Models;
using Api.Mqtt;
using Api.Mqtt.MessageModels;
using Api.Services;
using Api.Services.Events;
using Api.Test.Database;
using Api.Test.Mocks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Testcontainers.PostgreSql;
using Xunit;

namespace Api.Test.EventHandlers
{
    public class TestMissionEventHandler : IAsyncLifetime, IAsyncDisposable
    {
        private FlotillaDbContext Context => CreateContext();
        public required TestWebApplicationFactory<Program> Factory;
        public required IServiceProvider ServiceProvider;

        public required PostgreSqlContainer Container;
        public required string ConnectionString;

        public required DatabaseUtilities DatabaseUtilities;

        public required IMissionRunService MissionRunService;
        public required IRobotService RobotService;
        public required IMissionSchedulingService MissionSchedulingService;

        public required MqttService MqttService;
        public required EventAggregatorSingletonService EventAggregatorSingletonService;
        public required MockIsarService IsarService;

        public async ValueTask InitializeAsync()
        {
            (Container, ConnectionString, var connection) =
                await TestSetupHelpers.ConfigurePostgreSqlDatabase();
            Factory = TestSetupHelpers.ConfigureWebApplicationFactory(
                postgreSqlConnectionString: ConnectionString
            );

            ServiceProvider = TestSetupHelpers.ConfigureServiceProvider(Factory);

            DatabaseUtilities = ServiceProvider.GetRequiredService<DatabaseUtilities>();
            MissionRunService = ServiceProvider.GetRequiredService<IMissionRunService>();
            RobotService = ServiceProvider.GetRequiredService<IRobotService>();
            MissionSchedulingService =
                ServiceProvider.GetRequiredService<IMissionSchedulingService>();
            EventAggregatorSingletonService =
                ServiceProvider.GetRequiredService<EventAggregatorSingletonService>();
            IsarService = (MockIsarService)ServiceProvider.GetRequiredService<IIsarService>();

            var mqttServiceLogger = new Mock<ILogger<MqttService>>().Object;
            MqttService = new MqttService(
                mqttServiceLogger,
                Factory.Configuration!,
                EventAggregatorSingletonService
            );
        }

        public static async ValueTask DisposeAsync()
        {
            await Task.CompletedTask;
        }

        async ValueTask IAsyncDisposable.DisposeAsync()
        {
            await Task.CompletedTask;
            GC.SuppressFinalize(this);
        }

        private FlotillaDbContext CreateContext()
        {
            return TestSetupHelpers.ConfigurePostgreSqlContext(ConnectionString);
        }

        [Fact]
        public async Task ScheduledMissionStartedWhenSystemIsAvailable()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            var inspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode
            );
            var robot = await DatabaseUtilities.NewRobot(
                RobotStatus.Available,
                installation,
                inspectionArea.Id
            );
            var missionDefinition = await DatabaseUtilities.NewMissionDefinition(
                id: null,
                installationCode: installation.InstallationCode,
                inspectionArea: inspectionArea,
                tasks:
                [
                    new()
                    {
                        RobotPose = new Pose { },
                        SensorType = SensorType.Image,
                    },
                ],
                lastSuccessfulRun: null,
                writeToDatabase: false
            );
            var missionRun = await DatabaseUtilities.NewMissionRun(
                missionDefinition: missionDefinition,
                robot: robot,
                writeToDatabase: false,
                missionStatus: MissionStatus.Queued
            );

            // Act
            await MissionRunService.Create(missionRun);
            await MissionSchedulingService.StartNextMissionRunIfSystemIsAvailable(robot);
            Thread.Sleep(1000);

            // Assert
            Assert.True(IsarService.isStartCalled);
            Assert.True(IsarService.isStarted);
        }

        [Fact]
        public async Task SecondScheduledMissionQueuedIfRobotIsBusy()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            var inspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode
            );
            var robot = await DatabaseUtilities.NewRobot(
                RobotStatus.Busy,
                installation,
                inspectionArea.Id
            );
            var missionDefinition = await DatabaseUtilities.NewMissionDefinition(
                id: null,
                installationCode: installation.InstallationCode,
                inspectionArea: inspectionArea,
                tasks:
                [
                    new()
                    {
                        RobotPose = new Pose { },
                        SensorType = SensorType.Image,
                    },
                ],
                lastSuccessfulRun: null,
                writeToDatabase: false
            );
            var missionRunOne = await DatabaseUtilities.NewMissionRun(
                missionDefinition: missionDefinition,
                robot: robot,
                writeToDatabase: false,
                missionStatus: MissionStatus.Ongoing
            );
            await MissionRunService.Create(missionRunOne);
            await MissionSchedulingService.StartNextMissionRunIfSystemIsAvailable(robot);

            // Act
            var missionRunTwo = await DatabaseUtilities.NewMissionRun(
                missionDefinition: missionDefinition,
                robot: robot,
                writeToDatabase: false,
                missionStatus: MissionStatus.Queued
            );
            await MissionRunService.Create(missionRunTwo);
            await MissionSchedulingService.StartNextMissionRunIfSystemIsAvailable(robot);

            // Assert
            await TestSetupHelpers.WaitFor(async () =>
            {
                return IsarService.isStartCalled;
            });
            Thread.Sleep(100);
            Assert.False(IsarService.isStarted);
            var postTestMissionRunTwo = await MissionRunService.ReadById(
                missionRunTwo.Id,
                readOnly: true
            );
            Assert.Equal(MissionStatus.Queued, postTestMissionRunTwo!.Status);
        }

        [Fact]
        public async Task NewMissionIsStartedWhenRobotBecomesAvailable()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            var inspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode
            );
            var robot = await DatabaseUtilities.NewRobot(
                RobotStatus.Busy,
                installation,
                inspectionArea.Id
            );
            var missionDefinition = await DatabaseUtilities.NewMissionDefinition(
                id: null,
                installationCode: installation.InstallationCode,
                inspectionArea: inspectionArea,
                tasks:
                [
                    new()
                    {
                        RobotPose = new Pose { },
                        SensorType = SensorType.Image,
                    },
                ],
                lastSuccessfulRun: null,
                writeToDatabase: false
            );
            var missionRun = await DatabaseUtilities.NewMissionRun(
                missionDefinition: missionDefinition,
                robot: robot,
                writeToDatabase: false,
                missionStatus: MissionStatus.Queued
            );

            await MissionRunService.Create(missionRun);
            await MissionSchedulingService.StartNextMissionRunIfSystemIsAvailable(robot);
            Thread.Sleep(100);

            var isarStatusMessage = new IsarStatusMessage
            {
                RobotName = robot.Name,
                IsarId = robot.IsarId,
                Status = RobotStatus.Available,
                Timestamp = DateTime.UtcNow,
            };

            // Act
            EventAggregatorSingletonService.Publish(isarStatusMessage);
            Thread.Sleep(5000); // When running all tests in VS code the test occasionally fails when this sleep too short

            // Assert
            var postTestMissionRun = await MissionRunService.ReadById(
                missionRun.Id,
                readOnly: true
            );
            // The mission should be queued until we get a status on MQTT
            Assert.Equal(MissionStatus.Queued, postTestMissionRun!.Status);
        }

        [Fact]
        public async Task MissionRunIsStartedForOtherAvailableRobotIfOneRobotHasAnOngoingMissionRun()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            var inspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode
            );
            var robotOne = await DatabaseUtilities.NewRobot(
                RobotStatus.Available,
                installation,
                inspectionArea.Id
            );
            var robotTwo = await DatabaseUtilities.NewRobot(
                RobotStatus.Available,
                installation,
                inspectionArea.Id
            );
            var missionDefinition = await DatabaseUtilities.NewMissionDefinition(
                id: null,
                installationCode: installation.InstallationCode,
                inspectionArea: inspectionArea,
                tasks:
                [
                    new()
                    {
                        RobotPose = new Pose { },
                        SensorType = SensorType.Image,
                    },
                ],
                lastSuccessfulRun: null,
                writeToDatabase: false
            );
            var missionRunOne = await DatabaseUtilities.NewMissionRun(
                missionDefinition: missionDefinition,
                robot: robotOne,
                writeToDatabase: false,
                missionStatus: MissionStatus.Queued
            );
            var missionRunTwo = await DatabaseUtilities.NewMissionRun(
                missionDefinition: missionDefinition,
                robot: robotTwo,
                writeToDatabase: false,
                missionStatus: MissionStatus.Queued
            );

            // Act (Ensure first mission is started)
            await MissionRunService.Create(missionRunOne);
            await MissionSchedulingService.StartNextMissionRunIfSystemIsAvailable(
                missionRunOne.Robot
            );
            Thread.Sleep(1000);

            // Assert
            var postStartMissionRunOne = await MissionRunService.ReadById(
                missionRunOne.Id,
                readOnly: true
            );
            Assert.NotNull(postStartMissionRunOne);
            // Status is queued until we get a new status on MQTT
            Assert.Equal(MissionStatus.Queued, postStartMissionRunOne.Status);

            // Act (Ensure second mission is started for second robot)
            await MissionRunService.Create(missionRunTwo);
            await MissionSchedulingService.StartNextMissionRunIfSystemIsAvailable(
                missionRunTwo.Robot
            );
            Thread.Sleep(1000);

            // Assert
            var postStartMissionRunTwo = await MissionRunService.ReadById(
                missionRunTwo.Id,
                readOnly: true
            );
            Assert.NotNull(postStartMissionRunTwo);
            // Status is queued until we get a new status on MQTT
            Assert.Equal(MissionStatus.Queued, postStartMissionRunTwo.Status);
        }

        [Fact]
        public async Task MissionCompletionIsProcessedBeforeSchedulingNextMission()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            var inspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode
            );
            var robot = await DatabaseUtilities.NewRobot(
                RobotStatus.Busy,
                installation,
                inspectionArea.Id
            );
            var missionDefinition = await DatabaseUtilities.NewMissionDefinition(
                id: null,
                installationCode: installation.InstallationCode,
                inspectionArea: inspectionArea,
                tasks:
                [
                    new()
                    {
                        RobotPose = new Pose { },
                        SensorType = SensorType.Image,
                    },
                ],
                lastSuccessfulRun: null,
                writeToDatabase: false
            );
            var missionRunOne = await DatabaseUtilities.NewMissionRun(
                missionDefinition: missionDefinition,
                robot: robot,
                writeToDatabase: true,
                missionStatus: MissionStatus.Ongoing
            );
            var missionRunTwo = await DatabaseUtilities.NewMissionRun(
                missionDefinition: missionDefinition,
                robot: robot,
                writeToDatabase: true,
                missionStatus: MissionStatus.Queued
            );

            var missionStarted = new TaskCompletionSource<(
                string MissionId,
                MissionStatus PreviousStatus
            )>(TaskCreationOptions.RunContinuationsAsynchronously);
            IsarService.OnMissionStarted = async mission =>
            {
                await using var context = CreateContext();
                var previousStatus = await context
                    .MissionRuns.Where(run => run.Id == missionRunOne.Id)
                    .Select(run => run.Status)
                    .SingleAsync();
                missionStarted.TrySetResult((mission.Id, previousStatus));
            };

            // Act
            var isarMissionMessage = new IsarMissionMessage
            {
                RobotName = robot.Name,
                IsarId = robot.IsarId,
                MissionId = missionRunOne.Id,
                Status = "successful",
                Timestamp = DateTime.UtcNow,
            };

            EventAggregatorSingletonService.Publish(isarMissionMessage);
            EventAggregatorSingletonService.Publish(
                new IsarStatusMessage
                {
                    RobotName = robot.Name,
                    IsarId = robot.IsarId,
                    Status = RobotStatus.Available,
                    Timestamp = DateTime.UtcNow,
                }
            );

            // Assert
            var started = await missionStarted.Task.WaitAsync(
                TimeSpan.FromSeconds(10),
                TestContext.Current.CancellationToken
            );
            Assert.Equal(missionRunTwo.Id, started.MissionId);
            Assert.Equal(MissionStatus.Successful, started.PreviousStatus);
            var postTestMissionRunTwo = await MissionRunService.ReadById(
                missionRunTwo.Id,
                readOnly: true
            );
            Assert.NotNull(postTestMissionRunTwo);
            Assert.Equal(MissionStatus.Queued, postTestMissionRunTwo.Status);
        }

        [Fact]
        public async Task IsarStatusTriggersNextMissionEvenIfOtherMissionIsOngoing()
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            var inspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode
            );
            var robot = await DatabaseUtilities.NewRobot(
                RobotStatus.Busy,
                installation,
                inspectionArea.Id
            );
            var missionDefinition = await DatabaseUtilities.NewMissionDefinition(
                id: null,
                installationCode: installation.InstallationCode,
                inspectionArea: inspectionArea,
                tasks:
                [
                    new()
                    {
                        RobotPose = new Pose { },
                        SensorType = SensorType.Image,
                    },
                ],
                lastSuccessfulRun: null,
                writeToDatabase: false
            );
            var missionRunOne = await DatabaseUtilities.NewMissionRun(
                missionDefinition: missionDefinition,
                robot: robot,
                writeToDatabase: true,
                missionStatus: MissionStatus.Ongoing
            );
            var missionRunTwo = await DatabaseUtilities.NewMissionRun(
                missionDefinition: missionDefinition,
                robot: robot,
                writeToDatabase: true,
                missionStatus: MissionStatus.Queued
            );
            Assert.False(IsarService.isStartCalled);
            Assert.False(IsarService.isStarted);

            // Act
            var isarStatusMessage = new IsarStatusMessage
            {
                RobotName = robot.Name,
                IsarId = robot.IsarId,
                Status = RobotStatus.Available,
                Timestamp = DateTime.UtcNow,
            };
            EventAggregatorSingletonService.Publish(isarStatusMessage);

            // Assert
            await TestSetupHelpers.WaitFor(async () =>
            {
                return IsarService.isStarted;
            });
            Assert.True(IsarService.isStartCalled);
            Assert.True(IsarService.isStarted);
        }

        [Theory]
        [InlineData(false, "successful", MissionStatus.Successful)]
        [InlineData(true, "successful", MissionStatus.Successful)]
        [InlineData(true, "aborted", MissionStatus.Aborted)]
        public async Task MissionStatusUpdate(
            bool storedMission,
            string status,
            MissionStatus expected
        )
        {
            // Arrange
            var installation = await DatabaseUtilities.NewInstallation();
            var plant = await DatabaseUtilities.NewPlant(installation.InstallationCode);
            var inspectionArea = await DatabaseUtilities.NewInspectionArea(
                installation.InstallationCode,
                plant.PlantCode
            );
            var robot = await DatabaseUtilities.NewRobot(
                RobotStatus.Busy,
                installation,
                inspectionArea.Id
            );
            var missionDefinition = await DatabaseUtilities.NewMissionDefinition(
                id: null,
                installationCode: installation.InstallationCode,
                inspectionArea: inspectionArea,
                tasks:
                [
                    new()
                    {
                        RobotPose = new Pose { },
                        SensorType = SensorType.Image,
                    },
                ],
                lastSuccessfulRun: null,
                writeToDatabase: false
            );
            if (storedMission)
            {
                missionDefinition.RobotMissionId = "DiagnosticRoutine";
                missionDefinition.Tasks = [];
                robot.RobotCapabilities = [RobotCapabilitiesEnum.stored_mission];
                await RobotService.Update(robot);
            }
            var missionRun = await DatabaseUtilities.NewMissionRun(
                missionDefinition: missionDefinition,
                robot: robot,
                writeToDatabase: true,
                missionStatus: MissionStatus.Ongoing
            );

            // Act
            var isarMissionMessage = new IsarMissionMessage
            {
                RobotName = robot.Name,
                IsarId = robot.IsarId,
                MissionId = missionRun.Id,
                Status = status,
                Timestamp = DateTime.UtcNow,
            };
            if (status == "aborted")
                EventAggregatorSingletonService.Publish(
                    new IsarMissionAbortedMessage
                    {
                        RobotName = robot.Name,
                        IsarId = robot.IsarId,
                        MissionId = missionRun.Id,
                        Reason = "Stored mission stopped",
                        Timestamp = DateTime.UtcNow,
                    }
                );
            else
                EventAggregatorSingletonService.Publish(isarMissionMessage);

            // Assert
            await TestSetupHelpers.WaitFor(async () =>
            {
                var postTestMissionRun = await MissionRunService.ReadById(
                    missionRun.Id,
                    readOnly: true
                );
                return postTestMissionRun!.Status == expected;
            });
        }
    }
}
