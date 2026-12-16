using System.Text.Json;
using Api.Database.Models;
using Api.Utilities;

namespace Api.Services
{
    public interface IMissionSchedulingService
    {
        public Task<bool> CreateAndScheduleMissionRun(Robot robot, MissionRun missionRun);

        public Task<bool> UnscheduleMission(MissionRun missionRun);

        public Task<MissionRun> UpdateAbortedMission(
            string robotId,
            string? isarMissionRunId,
            string? stopReason = null
        );
    }

    public class MissionSchedulingService(
        ILogger<MissionSchedulingService> logger,
        IMissionRunService missionRunService,
        IRobotService robotService,
        IIsarService isarService,
        ISignalRService signalRService,
        IErrorHandlingService errorHandlingService,
        IInspectionAreaService inspectionAreaService,
        IExclusionAreaService exclusionAreaService
    ) : IMissionSchedulingService
    {
        public async Task<bool> CreateAndScheduleMissionRun(Robot robot, MissionRun missionRun)
        {
            logger.LogInformation(
                "Robot {robotName} has status {robotStatus} and current inspection area id {areaId}. Starting mission with inspection area id {missionAreaId}",
                robot.Name,
                robot.Status,
                robot.CurrentInspectionAreaId,
                missionRun.InspectionArea.Id
            );

            if (robot.CurrentInspectionAreaId == null)
            {
                logger.LogError(
                    "Robot {RobotName} with Id {RobotId} is not on an inspection area.",
                    robot.Name,
                    robot.Id
                );
                signalRService.ReportGeneralFailToSignalR(
                    robot,
                    $"Robot {robot.Name} is not in an Inspection Area",
                    "Robot is not in an Inspection Area and therefore cannot start a mission."
                );
                return false;
            }

            var currentInspectionArea = await inspectionAreaService.ReadById(
                robot.CurrentInspectionAreaId,
                readOnly: true
            );

            if (currentInspectionArea == null)
            {
                logger.LogError(
                    "Robot {RobotName} with Id {RobotId} is not on a valid inspection area.",
                    robot.Name,
                    robot.Id
                );
                return false;
            }

            if (missionRun.Tasks.Count == 0 && missionRun.RobotMissionId is null)
            {
                logger.LogError(
                    "MissionRun {MissionRunId} was not started on robot {RobotId} as the mission has no tasks",
                    missionRun.Id,
                    robot.Id
                );
                return false;
            }

            missionRun.Tasks = await exclusionAreaService.FilterOutExcludedMissionTasks(
                missionRun.Tasks,
                missionRun.InstallationCode
            );

            if (missionRun.Tasks.Count == 0 && missionRun.RobotMissionId is null)
            {
                logger.LogWarning(
                    "MissionRun {MissionRunId} was not started on robot {RobotId} as all its tasks are in exclusion areas",
                    missionRun.Id,
                    robot.Id
                );
                return false;
            }

            if (
                !missionRun.InspectionArea.Id.Equals(
                    robot.CurrentInspectionAreaId,
                    StringComparison.InvariantCultureIgnoreCase
                )
            )
            {
                logger.LogError(
                    "Robot {RobotName} with Id {RobotId} is not on the same inspection area as the mission run with Id {MissionRunId}",
                    robot.Name,
                    robot.Id,
                    missionRun.Id
                );
                return false;
            }

            if (missionRun.IncludesUnsupportedInspectionType())
            {
                logger.LogError(
                    "Robot {RobotName} with Id {RobotId} cannot start mission with Id {MissionRunId} as it requires unsupported inspection types",
                    robot.Name,
                    robot.Id,
                    missionRun.Id
                );
                return false;
            }
            if (
                missionRun.RobotMissionId is not null
                && robot.RobotCapabilities?.Contains(RobotCapabilitiesEnum.stored_mission) != true
            )
            {
                logger.LogError(
                    "Robot {RobotName} with Id {RobotId} cannot start stored mission with Id {MissionRunId} as it lacks the required capability",
                    robot.Name,
                    robot.Id,
                    missionRun.Id
                );
                return false;
            }

            try
            {
                await missionRunService.Create(missionRun);
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Failed to create mission run {MissionRunId}. {ErrorMessage}",
                    missionRun.Id,
                    ex.Message
                );
                return false;
            }

            try
            {
                await StartMissionRun(missionRun, robot);
                return true;
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Mission run {MissionRunId} was not started successfully. {ErrorMessage}",
                    missionRun.Id,
                    ex.Message
                );
                await missionRunService.Delete(missionRun.Id);
                return false;
            }
        }

        public async Task<MissionRun> UpdateAbortedMission(
            string robotId,
            string? isarMissionRunId,
            string? stopReason = null
        )
        {
            var robot = await robotService.ReadById(robotId, readOnly: true);
            if (robot == null)
            {
                string errorMessage = $"Robot with ID: {robotId} was not found in the database";
                logger.LogError("{Message}", errorMessage);
                throw new RobotNotFoundException(errorMessage);
            }

            if (isarMissionRunId is null)
            {
                if (robot.CurrentMissionId is null)
                {
                    string errorMessage =
                        $"Robot {robotId} has no current mission to be moved back to the queue";
                    logger.LogWarning("{Message}", errorMessage);
                    throw new MissionRunNotFoundException(errorMessage);
                }
                isarMissionRunId = robot.CurrentMissionId;
            }

            var missionRun = await missionRunService.ReadById(isarMissionRunId, readOnly: true);
            if (missionRun is null)
            {
                string errorMessage =
                    $"Mission {isarMissionRunId} on robot {robotId} was not found and could not be put back on the queue";
                logger.LogWarning("{Message}", errorMessage);
                throw new MissionRunNotFoundException(errorMessage);
            }

            await AbortMissionRun(missionRun, stopReason ?? "");

            try
            {
                if (robot.CurrentMissionId == missionRun.Id)
                {
                    await robotService.UpdateCurrentMissionId(robot.Id, null);
                }
            }
            catch (RobotNotFoundException) { }
            catch (MissionNotFoundException)
            {
                logger.LogError(
                    "Mission not found when setting last mission run for mission definition {missionId}",
                    missionRun.MissionId
                );
            }

            return missionRun;
        }

        public async Task AbortMissionRun(MissionRun missionRun, string abortReason)
        {
            await missionRunService.UpdateMissionRunProperty(
                missionRun.Id,
                "Status",
                MissionStatus.Aborted
            );
            await missionRunService.UpdateMissionRunProperty(
                missionRun.Id,
                "StatusReason",
                abortReason
            );
        }

        public async Task<bool> UnscheduleMission(MissionRun missionRun)
        {
            try
            {
                await isarService.UnscheduleMission(missionRun.Robot, missionRun.Id);
                await missionRunService.Delete(missionRun.Id);
                return true;
            }
            catch (MissionNotFoundException)
            {
                await missionRunService.Delete(missionRun.Id);
                return true;
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Mission run {MissionRunId} was not unscheduled successfully. {ErrorMessage}",
                    missionRun.Id,
                    ex.Message
                );
                return false;
            }
        }

        private async Task StartMissionRun(MissionRun queuedMissionRun, Robot robot)
        {
            // Reset status reason in case this is a restarted mission run
            if (queuedMissionRun.StatusReason != null)
            {
                await missionRunService.UpdateMissionRunProperty(
                    queuedMissionRun.Id,
                    "StatusReason",
                    null
                );
            }

            try
            {
                await isarService.ScheduleMission(robot, queuedMissionRun);
            }
            catch (HttpRequestException e)
            {
                string errorMessage = $"Could not reach ISAR at {robot.IsarUri}";
                logger.LogError(e, "{Message}", errorMessage);
                await errorHandlingService.HandleLosingConnectionToIsar(robot.Id);
                throw new IsarCommunicationException(errorMessage);
            }
            catch (MissionException e)
            {
                const string ErrorMessage = "Error while starting ISAR mission";
                logger.LogError(e, "{Message}", ErrorMessage);
                throw new IsarCommunicationException(ErrorMessage);
            }
            catch (JsonException e)
            {
                const string ErrorMessage = "Error while processing of the response from ISAR";
                logger.LogError(e, "{Message}", ErrorMessage);
                throw new IsarCommunicationException(ErrorMessage);
            }

            logger.LogInformation("Started mission run '{Id}'", queuedMissionRun.Id);
        }
    }
}
