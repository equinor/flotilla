using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Api.Controllers.Models;
using Api.Database.Models;
using Api.Mqtt.MessageModels;
using Api.Services;
using Api.Services.ActionServices;
using Api.Services.Events;
using Api.Services.Models;
using Api.Utilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Api.EventHandlers
{
    /// <summary>
    ///     A background service which listens to events and performs callback functions.
    /// </summary>
    public class MqttEventHandler : EventHandlerBase
    {
        private readonly ILogger<MqttEventHandler> _logger;

        private readonly IServiceScopeFactory _scopeFactory;

        private readonly IMemoryCache _cache;
        private EventAggregatorSingletonService _eventAggregatorSingletonService;
        private readonly KeyedSequentialRunner _isarMessageRunner;

        private readonly ConcurrentDictionary<string, RobotMetricData> _batteryMetrics = new();
        private readonly ConcurrentDictionary<string, RobotMetricData> _pressureMetrics = new();

        private record RobotMetricData(
            float Value,
            string RobotId,
            string InstallationCode,
            DateTimeOffset Timestamp
        );

        public MqttEventHandler(
            ILogger<MqttEventHandler> logger,
            IServiceScopeFactory scopeFactory,
            IMemoryCache cache,
            Meter meter,
            EventAggregatorSingletonService eventAggregatorSingletonService
        )
        {
            _logger = logger;
            // Reason for using factory: https://www.thecodebuzz.com/using-dbcontext-instance-in-ihostedservice/
            _scopeFactory = scopeFactory;
            _cache = cache;
            _eventAggregatorSingletonService = eventAggregatorSingletonService;
            _isarMessageRunner = new KeyedSequentialRunner(logger);

            meter.CreateObservableGauge(
                "robot.battery.level",
                () =>
                {
                    return _batteryMetrics.Select(kvp => new Measurement<float>(
                        kvp.Value.Value,
                        new KeyValuePair<string, object?>("robot.id", kvp.Value.RobotId),
                        new KeyValuePair<string, object?>(
                            "installation.code",
                            kvp.Value.InstallationCode
                        )
                    ));
                },
                unit: "%",
                description: "Current battery level of the robot"
            );

            meter.CreateObservableGauge(
                "robot.pressure.level",
                () =>
                {
                    return _pressureMetrics.Select(kvp => new Measurement<float>(
                        kvp.Value.Value,
                        new KeyValuePair<string, object?>("robot.id", kvp.Value.RobotId),
                        new KeyValuePair<string, object?>(
                            "installation.code",
                            kvp.Value.InstallationCode
                        )
                    ));
                },
                unit: "bar",
                description: "Current pressure level of the robot"
            );

            Subscribe();
        }

        private IInstallationService InstallationService =>
            _scopeFactory.CreateScope().ServiceProvider.GetRequiredService<IInstallationService>();
        private ILastMissionRunService LastMissionRunService =>
            _scopeFactory
                .CreateScope()
                .ServiceProvider.GetRequiredService<ILastMissionRunService>();
        private IMissionRunService MissionRunService =>
            _scopeFactory.CreateScope().ServiceProvider.GetRequiredService<IMissionRunService>();
        private IMissionSchedulingService MissionSchedulingService =>
            _scopeFactory
                .CreateScope()
                .ServiceProvider.GetRequiredService<IMissionSchedulingService>();
        private IMissionTaskService MissionTaskService =>
            _scopeFactory.CreateScope().ServiceProvider.GetRequiredService<IMissionTaskService>();
        private IRobotService RobotService =>
            _scopeFactory.CreateScope().ServiceProvider.GetRequiredService<IRobotService>();
        private ISignalRService SignalRService =>
            _scopeFactory.CreateScope().ServiceProvider.GetRequiredService<ISignalRService>();
        private ITaskDurationService TaskDurationService =>
            _scopeFactory.CreateScope().ServiceProvider.GetRequiredService<ITaskDurationService>();

        public override void Subscribe()
        {
            // Messages that change robot, mission or task state are handled in order per robot
            SubscribeInOrder<IsarStatusMessage>(m => m.IsarId, OnIsarStatus);
            SubscribeInOrder<IsarRobotInfoMessage>(m => m.IsarId, OnIsarRobotInfo);
            SubscribeInOrder<IsarMissionMessage>(m => m.IsarId, OnIsarMissionUpdate);
            SubscribeInOrder<IsarTaskMessage>(m => m.IsarId, OnIsarTaskUpdate);
            SubscribeInOrder<IsarMissionAbortedMessage>(m => m.IsarId, OnIsarMissionAborted);
            SubscribeInOrder<IsarStartupMessage>(m => m.IsarId, OnIsarStartup);
            SubscribeInOrder<IsarQueueMessage>(m => m.IsarId, OnIsarQueue);
            _eventAggregatorSingletonService.Subscribe<IsarBatteryMessage>(OnIsarBatteryUpdate);
            _eventAggregatorSingletonService.Subscribe<IsarPressureMessage>(OnIsarPressureUpdate);
            _eventAggregatorSingletonService.Subscribe<IsarPoseMessage>(OnIsarPoseUpdate);
            _eventAggregatorSingletonService.Subscribe<IsarCloudHealthMessage>(
                OnIsarCloudHealthUpdate
            );
            _eventAggregatorSingletonService.Subscribe<IsarInterventionNeededMessage>(
                OnIsarInterventionNeededUpdate
            );
            _eventAggregatorSingletonService.Subscribe<SaraInspectionResultMessage>(
                OnSaraInspectionResultUpdate
            );
            _eventAggregatorSingletonService.Subscribe<SaraInspectionRecordMessage>(
                OnSaraInspectionRecordAvailable
            );
            _eventAggregatorSingletonService.Subscribe<SaraAnalysisResultMessage>(
                OnSaraAnalysisResultMessage
            );
        }

        private void SubscribeInOrder<T>(Func<T, string> isarId, Func<T, Task> handler)
        {
            _eventAggregatorSingletonService.Subscribe<T>(message =>
                _isarMessageRunner.Enqueue(isarId(message), () => handler(message))
            );
        }

        public override void Unsubscribe() { }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await stoppingToken;
        }

        private async Task OnIsarStatus(IsarStatusMessage isarStatus)
        {
            var robot = await RobotService.ReadByIsarId(isarStatus.IsarId, readOnly: true);

            if (robot == null)
            {
                _logger.LogInformation(
                    "Received message from unknown ISAR instance {Id} with robot name {Name}",
                    isarStatus.IsarId,
                    isarStatus.RobotName
                );
                return;
            }

            if (robot.Status == isarStatus.Status)
            {
                return;
            }

            _logger.LogInformation(
                "OnIsarStatus: Robot {robotName} has status {robotStatus} and current inspection area id {areaId}",
                robot.Name,
                robot.Status,
                robot.CurrentInspectionAreaId
            );

            await RobotService.UpdateRobotStatus(robot.Id, isarStatus.Status);
            robot.Status = isarStatus.Status;

            _logger.LogInformation(
                "Updated status for robot {Name} to {Status}",
                robot.Name,
                robot.Status
            );

            _logger.LogInformation(
                "OnIsarStatus: Robot {robotName} has status {robotStatus} and current inspection area id {areaId}",
                robot.Name,
                robot.Status,
                robot.CurrentInspectionAreaId
            );
        }

        private async Task<Robot?> GetCachedRobotByIsarId(string isarId)
        {
            if (!_cache.TryGetValue(isarId, out Robot? cachedRobot) || cachedRobot == null)
            {
                var robot = await RobotService.ReadByIsarId(isarId);

                if (robot == null)
                    return null;
                var cacheEntryOptions = new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(1),
                };
                _cache.Set(isarId, robot, cacheEntryOptions);
                cachedRobot = robot;
            }
            return cachedRobot;
        }

        private async void UpdateCachedRobot(Robot robot)
        {
            var cacheEntryOptions = new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(1),
            };
            _cache.Set(robot.IsarId, robot, cacheEntryOptions);
        }

        private async Task OnIsarRobotInfo(IsarRobotInfoMessage isarRobotInfo)
        {
            try
            {
                var robot = await RobotService.ReadByIsarId(isarRobotInfo.IsarId);

                if (robot == null)
                {
                    robot = await RobotService.ReadByIsarId(
                        isarRobotInfo.IsarId,
                        includeDeprecated: true
                    );
                    if (robot == null)
                    {
                        await RegisterRobot(isarRobotInfo);
                        return;
                    }

                    await RobotService.UpdateDeprecated(robot.Id, false);
                    robot.Deprecated = false;
                    _logger.LogInformation(
                        "Restored deprecated robot {RobotId} registered by ISAR instance {IsarId}",
                        robot.Id,
                        isarRobotInfo.IsarId
                    );
                }
                List<string> updatedFields = [];

                if (
                    (
                        isarRobotInfo.Host is not null
                        && !string.Equals(
                            isarRobotInfo.Host,
                            robot.Host,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    || isarRobotInfo.Port != robot.Port
                )
                {
                    robot.Host = isarRobotInfo.Host ?? robot.Host;
                    robot.Port = isarRobotInfo.Port;
                    updatedFields.Add("Endpoint");
                }

                if (
                    isarRobotInfo.CurrentInstallation is not null
                    && robot.CurrentInstallation.InstallationCode.ToLowerInvariant()
                        != isarRobotInfo.CurrentInstallation.ToLowerInvariant()
                )
                {
                    var installation = await InstallationService.ReadByInstallationCode(
                        isarRobotInfo.CurrentInstallation,
                        readOnly: true
                    );

                    if (installation is null)
                    {
                        _logger.LogError(
                            new InstallationNotFoundException(
                                $"No installation with code {isarRobotInfo.CurrentInstallation} found"
                            ),
                            "Could not update robot installation as the installation was not found"
                        );
                        return;
                    }
                    UpdateCurrentInstallationIfChanged(installation, ref robot, ref updatedFields);
                }

                if (isarRobotInfo.Capabilities is not null)
                    UpdateRobotCapabilitiesIfChanged(
                        isarRobotInfo.Capabilities,
                        ref robot,
                        ref updatedFields
                    );
                if (updatedFields.Count < 1)
                    return;

                await RobotService.Update(robot);
                _logger.LogInformation(
                    "Updated robot '{Id}' ('{RobotName}') in database: {Updates}",
                    robot.Id,
                    robot.Name,
                    updatedFields
                );

                UpdateCachedRobot(robot);
            }
            catch (DbUpdateException e)
            {
                _logger.LogError(e, "Could not update robot in db");
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Could not update robot in db");
            }
        }

        private async Task RegisterRobot(IsarRobotInfoMessage isarRobotInfo)
        {
            try
            {
                await RobotService.CreateFromQuery(
                    new CreateRobotQuery
                    {
                        IsarId = isarRobotInfo.IsarId,
                        Name = isarRobotInfo.RobotName,
                        RobotType = isarRobotInfo.RobotType,
                        SerialNumber = isarRobotInfo.SerialNumber,
                        CurrentInstallationCode = isarRobotInfo.CurrentInstallation,
                        Documentation = isarRobotInfo.DocumentationQueries,
                        Host = isarRobotInfo.Host,
                        Port = isarRobotInfo.Port,
                        RobotCapabilities = isarRobotInfo.Capabilities,
                        Status = RobotStatus.Busy,
                    }
                );
            }
            catch (RobotAlreadyExistsException)
            {
                _logger.LogWarning(
                    "ISAR instance {IsarId} was registered concurrently; keeping the existing robot",
                    isarRobotInfo.IsarId
                );
            }
        }

        private static void UpdateCurrentInstallationIfChanged(
            Installation newCurrentInstallation,
            ref Robot robot,
            ref List<string> updatedFields
        )
        {
            if (
                newCurrentInstallation.InstallationCode.Equals(
                    robot.CurrentInstallation?.InstallationCode,
                    StringComparison.Ordinal
                )
            )
                return;

            updatedFields.Add(
                $"\nCurrentInstallation ({robot.CurrentInstallation} -> {newCurrentInstallation})\n"
            );
            robot.CurrentInstallation = newCurrentInstallation;
        }

        public static void UpdateRobotCapabilitiesIfChanged(
            IList<RobotCapabilitiesEnum> newRobotCapabilities,
            ref Robot robot,
            ref List<string> updatedFields
        )
        {
            if (
                robot.RobotCapabilities != null
                && Enumerable.SequenceEqual(newRobotCapabilities, robot.RobotCapabilities)
            )
                return;

            updatedFields.Add(
                $"\nRobotCapabilities ({robot.RobotCapabilities} -> {newRobotCapabilities})\n"
            );
            robot.RobotCapabilities = newRobotCapabilities;
        }

        private async Task OnIsarMissionAborted(IsarMissionAbortedMessage isarAbortedMission)
        {
            var robot = await RobotService.ReadByIsarId(isarAbortedMission.IsarId, readOnly: true);
            if (robot is null)
            {
                _logger.LogError(
                    "Could not find robot '{RobotName}' with ISAR id '{IsarId}'",
                    isarAbortedMission.RobotName,
                    isarAbortedMission.IsarId
                );
                return;
            }

            try
            {
                var missionRun = await MissionRunService.UpdateAbortedMission(
                    robot.Id,
                    isarAbortedMission.MissionId,
                    isarAbortedMission.Reason
                );

                _logger.LogInformation(
                    "Mission '{Id}' (ISARMissionID='{IsarMissionId}') was aborted by ISAR for robot '{RobotName}' with ISAR id '{IsarId}': {Reason}",
                    missionRun.Id,
                    isarAbortedMission.MissionId,
                    isarAbortedMission.RobotName,
                    isarAbortedMission.IsarId,
                    isarAbortedMission.Reason
                );
            }
            catch (RobotNotFoundException)
            {
                _logger.LogWarning(
                    "Mission with ISAR ID '{IsarMissionId}' was aborted by ISAR with ISAR id '{IsarId}' but that robot could not be found: {Reason}",
                    isarAbortedMission.MissionId,
                    isarAbortedMission.IsarId,
                    isarAbortedMission.Reason
                );
            }
            catch (MissionRunNotFoundException)
            {
                _logger.LogWarning(
                    "Mission with ISAR ID '{IsarMissionId}' was aborted by ISAR with ISAR id '{IsarId}' but could not be found: {Reason}",
                    isarAbortedMission.MissionId,
                    isarAbortedMission.IsarId,
                    isarAbortedMission.Reason
                );
            }
            catch (Exception e)
            {
                _logger.LogError(
                    "Mission with ISAR ID '{IsarMissionId}' was aborted by ISAR with ISAR id '{IsarId}' but an unhandled exception occured: {Reason}",
                    isarAbortedMission.MissionId,
                    isarAbortedMission.IsarId,
                    e.StackTrace
                );
            }
        }

        private async Task OnIsarMissionUpdate(IsarMissionMessage isarMission)
        {
            MissionStatus status;
            try
            {
                status = MissionRun.GetMissionStatusFromString(isarMission.Status);
            }
            catch (ArgumentException e)
            {
                _logger.LogError(
                    e,
                    "Failed to parse mission status from MQTT message. Mission with ISARMissionId '{IsarMissionId}' was not updated",
                    isarMission.MissionId
                );
                return;
            }

            var flotillaMissionRun = await MissionRunService.ReadById(
                isarMission.MissionId,
                readOnly: true,
                includeDeprecated: true
            );
            if (flotillaMissionRun is null)
            {
                _logger.LogInformation(
                    $"Mission with isar mission Id {isarMission.MissionId} was not found. This is expected if the mission is a return home mission."
                );

                var isarRobot = await RobotService.ReadByIsarId(isarMission.IsarId, readOnly: true);

                // Check if return home mission fails
                if (status == MissionStatus.Failed && isarRobot != null)
                {
                    string errorDescription = isarMission.ErrorDescription
                        ?? "The initiated mission failed";
                    string reportMessage = $"Failed mission for robot {isarRobot.Name}";

                    SignalRService.ReportGeneralFailToSignalR(
                        isarRobot,
                        reportMessage,
                        errorDescription
                    );
                }

                return;
            }

            if (
                flotillaMissionRun.Status == MissionStatus.Aborted
                && status == MissionStatus.Cancelled
            )
                status = MissionStatus.Aborted;

            if (
                status == MissionStatus.Successful
                && flotillaMissionRun.Tasks.Any(task =>
                    task.Status == Database.Models.TaskStatus.Failed
                )
            )
                status = MissionStatus.PartiallySuccessful;
            else if (
                status == MissionStatus.Failed
                && flotillaMissionRun.Tasks.Any(task =>
                    task.Status == Database.Models.TaskStatus.Successful
                )
            )
                status = MissionStatus.PartiallySuccessful;

            MissionRun updatedFlotillaMissionRun;
            try
            {
                if (flotillaMissionRun.IsDeprecated)
                {
                    updatedFlotillaMissionRun = await MissionRunService.UpdateMissionRunProperty(
                        isarMission.MissionId,
                        "IsDeprecated",
                        false,
                        includeDeprecated: true
                    );
                    _logger.LogInformation(
                        $"Mission with isar mission Id {isarMission.MissionId} was deprecated on mission updated, setting to not deprecated."
                    );
                }

                if (isarMission.ErrorDescription?.Length >= 450)
                {
                    _logger.LogInformation(
                        $"Mission with isar mission Id {isarMission.MissionId} got error description: {isarMission.ErrorDescription} from ISAR. This text is more than 450 char and will be shorted down."
                    );
                    isarMission.ErrorDescription =
                        isarMission.ErrorDescription.Substring(0, 446) + "...";
                }

                updatedFlotillaMissionRun = await MissionRunService.UpdateMissionRunStatus(
                    isarMission.MissionId,
                    status,
                    isarMission.ErrorDescription
                );
            }
            catch (MissionRunNotFoundException)
            {
                return;
            }

            _logger.LogInformation(
                "Mission '{Id}' (ISARMissionID='{IsarMissionId}') status updated to '{Status}' for robot '{RobotName}' with ISAR id '{IsarId}'",
                updatedFlotillaMissionRun.Id,
                isarMission.MissionId,
                isarMission.Status,
                isarMission.RobotName,
                isarMission.IsarId
            );

            var robot = await RobotService.ReadByIsarId(isarMission.IsarId, readOnly: true);
            if (robot is null)
            {
                _logger.LogError(
                    "Could not find robot '{RobotName}' with ISAR id '{IsarId}'",
                    isarMission.RobotName,
                    isarMission.IsarId
                );
                return;
            }

            if (!updatedFlotillaMissionRun.IsCompleted)
            {
                await RobotService.UpdateCurrentMissionId(robot.Id, updatedFlotillaMissionRun.Id);
                robot.CurrentMissionId = updatedFlotillaMissionRun.Id;
                return;
            }

            _logger.LogInformation(
                "Robot '{Id}' ('{Name}') - completed mission run {MissionRunId}",
                robot.IsarId,
                robot.Name,
                updatedFlotillaMissionRun.Id
            );
            if (robot.CurrentMissionId == flotillaMissionRun.Id)
            {
                await RobotService.UpdateCurrentMissionId(robot.Id, null);
                robot.CurrentMissionId = null;
            }

            try
            {
                await LastMissionRunService.SetLastMissionRun(
                    updatedFlotillaMissionRun.Id,
                    updatedFlotillaMissionRun.MissionId
                );
            }
            catch (MissionNotFoundException)
            {
                _logger.LogError(
                    "Mission not found when setting last mission run for mission definition {missionId}",
                    updatedFlotillaMissionRun.MissionId
                );
                return;
            }

            await TaskDurationService.UpdateAverageDurationPerTask(robot);
        }

        private async Task OnIsarTaskUpdate(IsarTaskMessage task)
        {
            Database.Models.TaskStatus status;
            try
            {
                status = MissionTask.StatusFromString(task.Status);
            }
            catch (ArgumentException e)
            {
                _logger.LogError(
                    e,
                    "Failed to parse mission status from MQTT message. Mission '{Id}' was not updated",
                    task.MissionId
                );
                return;
            }

            try
            {
                await MissionTaskService.UpdateMissionTaskStatus(
                    task.TaskId,
                    status,
                    task.ErrorDescription
                );
            }
            catch (MissionTaskNotFoundException)
            {
                return;
            }

            _logger.LogInformation(
                "Task '{Id}' updated to '{Status}' for robot '{RobotName}' with ISAR id '{IsarId}'",
                task.TaskId,
                task.Status,
                task.RobotName,
                task.IsarId
            );

            var missionRun = await MissionRunService.ReadById(task.MissionId, readOnly: true);
            if (missionRun is null)
            {
                _logger.LogWarning(
                    "Mission run with ID {Id} was not found when updating task status",
                    task.MissionId
                );
                return;
            }

            _ = SignalRService.SendMessageAsync(
                "Mission run updated",
                missionRun.InspectionArea.Installation,
                new MissionRunResponse(missionRun)
            );
        }

        private async Task<(string, string)?> GetRobotInstallationCodeAndId(string robotIsarId)
        {
            var cachedRobot = await GetCachedRobotByIsarId(robotIsarId);
            if (cachedRobot == null)
                return null;

            return (cachedRobot.CurrentInstallation.InstallationCode, cachedRobot.Id);
        }

        private async void OnIsarBatteryUpdate(IsarBatteryMessage batteryStatus)
        {
            (string installationCode, string robotId)? installationCodeAndId =
                await GetRobotInstallationCodeAndId(batteryStatus.IsarId);

            if (installationCodeAndId == null)
                return;

            _batteryMetrics[batteryStatus.IsarId] = new RobotMetricData(
                batteryStatus.BatteryLevel,
                installationCodeAndId.Value.robotId,
                installationCodeAndId.Value.installationCode,
                DateTimeOffset.UtcNow
            );

            await SignalRService.SendMessageAsync(
                "Robot telemetry updated",
                installationCodeAndId.Value.installationCode,
                new UpdateRobotTelemetryMessage
                {
                    RobotId = installationCodeAndId.Value.robotId,
                    TelemetryName = "batteryState",
                    TelemetryValue = batteryStatus.BatteryState,
                }
            );
            await SignalRService.SendMessageAsync(
                "Robot telemetry updated",
                installationCodeAndId.Value.installationCode,
                new UpdateRobotTelemetryMessage
                {
                    RobotId = installationCodeAndId.Value.robotId,
                    TelemetryName = "batteryLevel",
                    TelemetryValue = batteryStatus.BatteryLevel,
                }
            );
        }

        private async void OnIsarPressureUpdate(IsarPressureMessage pressureStatus)
        {
            (string installationCode, string robotId)? installationCodeAndId =
                await GetRobotInstallationCodeAndId(pressureStatus.IsarId);

            if (installationCodeAndId == null)
                return;

            _pressureMetrics[pressureStatus.IsarId] = new RobotMetricData(
                pressureStatus.PressureLevel,
                installationCodeAndId.Value.robotId,
                installationCodeAndId.Value.installationCode,
                DateTimeOffset.UtcNow
            );

            await SignalRService.SendMessageAsync(
                "Robot telemetry updated",
                installationCodeAndId.Value.installationCode,
                new UpdateRobotTelemetryMessage
                {
                    RobotId = installationCodeAndId.Value.robotId,
                    TelemetryName = "pressureLevel",
                    TelemetryValue = pressureStatus.PressureLevel,
                }
            );
        }

        private async void OnIsarPoseUpdate(IsarPoseMessage poseStatus)
        {
            (string installationCode, string robotId)? installationCodeAndId =
                await GetRobotInstallationCodeAndId(poseStatus.IsarId);

            if (installationCodeAndId == null)
                return;

            var pose = new Pose(poseStatus.Pose);

            await SignalRService.SendMessageAsync(
                "Robot telemetry updated",
                installationCodeAndId.Value.installationCode,
                new UpdateRobotTelemetryMessage
                {
                    RobotId = installationCodeAndId.Value.robotId,
                    TelemetryName = "pose",
                    TelemetryValue = pose,
                }
            );
        }

        private async Task<MissionRun?> GetCachedMissionRunById(string missionRunId)
        {
            if (
                !_cache.TryGetValue(missionRunId, out MissionRun? cachedMission)
                || cachedMission == null
            )
            {
                var missionRun = await MissionRunService.ReadById(missionRunId);
                var cacheEntryOptions = new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(1),
                };
                _cache.Set(missionRunId, missionRun, cacheEntryOptions);
                cachedMission = missionRun;
            }
            return cachedMission;
        }

        private async Task OnIsarQueue(IsarQueueMessage isarQueue)
        {
            (string installationCode, string robotId)? installationCodeAndId =
                await GetRobotInstallationCodeAndId(isarQueue.IsarId);

            if (installationCodeAndId == null)
                return;

            var cachedMissions = (
                await Task.WhenAll(
                    isarQueue.MissionQueueIds.Select(async id => await GetCachedMissionRunById(id))
                )
            );
            var missionQueue = cachedMissions
                .Where(m => m != null)
                .Select(m => new MissionRunResponse(m!))
                .ToList();

            await SignalRService.SendMessageAsync(
                "Robot telemetry updated",
                installationCodeAndId.Value.installationCode,
                new UpdateRobotTelemetryMessage
                {
                    RobotId = installationCodeAndId.Value.robotId,
                    TelemetryName = "missionQueue",
                    TelemetryValue = missionQueue,
                }
            );
        }

        private async void OnIsarCloudHealthUpdate(IsarCloudHealthMessage cloudHealthStatus)
        {
            var robot = await RobotService.ReadByIsarId(cloudHealthStatus.IsarId, readOnly: true);
            if (robot == null)
            {
                _logger.LogInformation(
                    "Received message from unknown ISAR instance {Id} with robot name {Name}",
                    cloudHealthStatus.IsarId,
                    cloudHealthStatus.RobotName
                );
                return;
            }

            string message = $"Failed telemetry request for robot {cloudHealthStatus.RobotName}.";

            _eventAggregatorSingletonService.Publish(new TeamsMessageEventArgs(message));
        }

        private async void OnIsarInterventionNeededUpdate(
            IsarInterventionNeededMessage interventionNeededMessage
        )
        {
            var robot = await RobotService.ReadByIsarId(
                interventionNeededMessage.IsarId,
                readOnly: true
            );
            if (robot == null)
            {
                _logger.LogInformation(
                    "Received message from unknown ISAR instance {Id} with robot name {Name}",
                    interventionNeededMessage.IsarId,
                    interventionNeededMessage.RobotName
                );
                return;
            }

            string message =
                $"Intervention needed for robot {interventionNeededMessage.RobotName}. "
                + $"Reason: {interventionNeededMessage.Reason}";

            _ = SignalRService.SendMessageAsync(
                "Alert",
                robot.CurrentInstallation,
                new AlertResponse(
                    "InterventionNeeded",
                    $"Intervention needed for robot {robot.Name}",
                    interventionNeededMessage.Reason,
                    robot.CurrentInstallation.InstallationCode,
                    robot.Id
                )
            );

            _eventAggregatorSingletonService.Publish(new TeamsMessageEventArgs(message));
        }

        private async Task OnIsarStartup(IsarStartupMessage startupMessage)
        {
            var robot = await RobotService.ReadByIsarId(startupMessage.IsarId, readOnly: true);
            if (robot == null)
            {
                _logger.LogInformation(
                    "Received message from unknown ISAR instance {Id}",
                    startupMessage.IsarId
                );
                return;
            }

            _logger.LogInformation(
                "Received ISAR restart event for robot {robotName} with ISAR id {isarId}.",
                robot.Name,
                robot.IsarId
            );

            var missionToAbort = robot.CurrentMissionId;
            if (missionToAbort != null)
            {
                _logger.LogInformation(
                    "Robot {robotName} with ISAR id {isarId} has an ongoing mission. Aborting mission.",
                    robot.Name,
                    robot.IsarId
                );
                try
                {
                    var missionRun = await MissionRunService.UpdateAbortedMission(
                        robot.Id,
                        missionToAbort,
                        "Isar restarted during mission"
                    );

                    _logger.LogInformation(
                        "Mission with id '{Id}' was aborted for robot '{RobotName}' due to ISAR restart",
                        missionRun.Id,
                        robot.Name
                    );
                }
                catch (RobotNotFoundException)
                {
                    _logger.LogWarning(
                        "Could not find robot with id {RobotId} when attempting to abort mission '{MissionToAbort}' due to isar restart",
                        robot.Id,
                        missionToAbort
                    );
                }
                catch (MissionRunNotFoundException)
                {
                    _logger.LogWarning(
                        "Could not find mission with id {MissionToAbort} when attempting to abort mission due to isar restart",
                        missionToAbort
                    );
                }
                catch (Exception e)
                {
                    _logger.LogError(
                        "An unhandled exception occured when attempting to abort mission with id {MissionToAbort} on robot {RobotId} due to isar restart. Error message: {StackTrace}",
                        missionToAbort,
                        robot.Id,
                        e.StackTrace
                    );
                }
            }

            var queuedMissionRuns = await MissionRunService.ReadAll(
                new MissionRunQueryStringParameters
                {
                    Statuses = [MissionStatus.Queued],
                    RobotId = robot.Id,
                    PageSize = 100,
                    OrderBy = "CreationTime",
                }
            );
            foreach (var missionRun in queuedMissionRuns)
            {
                try
                {
                    await MissionRunService.Delete(missionRun.Id);
                    var error = await MissionSchedulingService.CreateAndScheduleMissionRun(
                        robot,
                        new MissionRun(missionRun)
                    );
                    if (error != null)
                    {
                        _logger.LogError(
                            "Failed to create and schedule mission run for robot {RobotId}: {Error}",
                            robot.Id,
                            error
                        );
                    }
                }
                catch (Exception e)
                {
                    _logger.LogError(
                        e,
                        "Failed to delete and reschedule queued mission run with id {MissionRunId}",
                        missionRun.Id
                    );
                }
            }
        }

        private async void OnSaraInspectionResultUpdate(
            SaraInspectionResultMessage inspectionResult
        )
        {
            await NotifyInspectionReady(inspectionResult.InspectionId, inspectionResult.MissionId);
        }

        private async void OnSaraInspectionRecordAvailable(
            SaraInspectionRecordMessage inspectionRecord
        )
        {
            await NotifyInspectionReady(inspectionRecord.InspectionId);
        }

        private async void OnSaraAnalysisResultMessage(SaraAnalysisResultMessage saraAnalysisResult)
        {
            foreach (var inspectionId in saraAnalysisResult.InspectionIds)
            {
                await NotifyInspectionReady(inspectionId);
            }
        }

        private async Task NotifyInspectionReady(string inspectionId, string? missionId = null)
        {
            var inspectionResultMessage = new InspectionResultMessage
            {
                InspectionId = inspectionId,
            };

            var missionRun = await MissionRunService.ReadByTaskId(inspectionId, readOnly: true);

            // Mission recordings have an inspection id that is not part of the mission run, so no
            // mission run is found from it. If SARA sends a mission id, we assume it is a video
            // recording; NotifyMissionRecordingReady validates that the mission run exists.
            if (missionRun is null && missionId is not null)
            {
                await NotifyMissionRecordingReady(missionId);
                return;
            }

            var installation = missionRun?.InspectionArea?.Installation;

            if (installation == null)
            {
                _logger.LogError(
                    "Installation could not be found when processing SARA inspection result update with inspection ID {InspectionId}",
                    inspectionId
                );
                return;
            }

            _ = SignalRService.SendMessageAsync(
                "Inspection Visulization Ready",
                installation,
                inspectionResultMessage
            );
        }

        private async Task NotifyMissionRecordingReady(string missionId)
        {
            var missionRun = await MissionRunService.ReadById(missionId, readOnly: true);
            var installation = missionRun?.InspectionArea?.Installation;
            if (installation == null)
            {
                _logger.LogWarning(
                    "Mission run {MissionId} could not be found when processing a SARA recording update",
                    missionId
                );
                return;
            }

            _ = SignalRService.SendMessageAsync(
                "Mission Recording Ready",
                installation,
                new MissionRecordingReadyMessage { MissionId = missionId }
            );
        }
    }
}
