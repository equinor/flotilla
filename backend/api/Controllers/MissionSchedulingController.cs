using Api.Controllers.Models;
using Api.Database.Models;
using Api.Services;
using Api.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [Route("missions")]
    public class MissionSchedulingController(
        IMissionDefinitionService missionDefinitionService,
        IMissionRunService missionRunService,
        IMissionSchedulingService missionSchedulingService,
        IInstallationService installationService,
        ILogger<MissionSchedulingController> logger,
        IRobotService robotService
    ) : ControllerBase
    {
        /// <summary>
        ///     Rerun a mission run, running only the parts that did not previously complete
        /// </summary>
        /// <remarks>
        ///     <para> This query runs the unfinished tasks of a previous mission run </para>
        /// </remarks>
        [HttpPost("rerun/{missionRunId}")]
        [Authorize(Policy = Role.User)]
        [ProducesResponseType(typeof(MissionRun), StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<MissionRun>> Rerun(
            [FromRoute] string missionRunId,
            [FromBody] ScheduleMissionQuery scheduledMissionQuery
        )
        {
            scheduledMissionQuery = Sanitize.SanitizeUserInput(scheduledMissionQuery);

            var robot = await robotService.GetRobotWithSchedulingPreCheck(
                scheduledMissionQuery.RobotId,
                readOnly: true
            );

            var missionRun = await missionRunService.ReadById(missionRunId, readOnly: true);
            if (missionRun == null)
                return NotFound("Mission run not found");

            var missionTasks = missionRun
                .Tasks.Where(t => t.Status != Database.Models.TaskStatus.Successful)
                .Select(t => new MissionTask(t))
                .ToList();

            if (missionTasks.Count == 0 && missionRun.RobotMissionId is null)
                return NotFound("No unfinished mission tasks were found for the requested mission");

            foreach (var task in missionTasks)
            {
                task.Id = Guid.NewGuid().ToString();
            }

            var newMissionRun = new MissionRun
            {
                Id = Guid.NewGuid().ToString(),
                Name = missionRun.Name,
                Robot = robot,
                MissionId = missionRun.MissionId,
                RobotMissionId = missionRun.RobotMissionId,
                Status = MissionStatus.Queued,
                Tasks = missionTasks,
                CreationTime = DateTime.UtcNow,
                InstallationCode = missionRun.InstallationCode,
                InspectionArea = missionRun.InspectionArea,
            };

            if (newMissionRun.Tasks.Any())
            {
                newMissionRun.SetEstimatedTaskDuration();
            }

            try
            {
                if (
                    !await missionSchedulingService.CreateAndScheduleMissionRun(
                        newMissionRun.Robot,
                        newMissionRun
                    )
                )
                {
                    return StatusCode(
                        StatusCodes.Status409Conflict,
                        "Not able to start mission on the robot."
                    );
                }
            }
            catch (MissionRunNotFoundException e)
            {
                logger.LogError(
                    $"Mission run created but then not found for robot ID: {newMissionRun.Robot.Id}. Exception: {e.Message}"
                );
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    "Not able to create mission run. "
                );
            }

            return CreatedAtAction(nameof(Rerun), new { id = newMissionRun.Id }, newMissionRun);
        }

        /// <summary>
        ///     Schedule an existing mission definition
        /// </summary>
        /// <remarks>
        ///     <para> This query schedules an existing mission and adds it to the database </para>
        /// </remarks>
        [HttpPost("schedule/{missionDefinitionId}")]
        [Authorize(Policy = Role.User)]
        [ProducesResponseType(typeof(MissionRun), StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<MissionRun>> Schedule(
            [FromRoute] string missionDefinitionId,
            [FromBody] ScheduleMissionQuery scheduledMissionQuery
        )
        {
            scheduledMissionQuery = Sanitize.SanitizeUserInput(scheduledMissionQuery);

            var robot = await robotService.GetRobotWithSchedulingPreCheck(
                scheduledMissionQuery.RobotId,
                readOnly: true
            );

            var missionDefinition = await missionDefinitionService.ReadById(
                missionDefinitionId,
                readOnly: true
            );
            if (missionDefinition == null)
            {
                return NotFound("Mission definition not found");
            }

            if (missionDefinition.Tasks.Count == 0 && missionDefinition.RobotMissionId is null)
            {
                return BadRequest("Mission definition has no tasks");
            }

            if (missionDefinition.InspectionArea.Id != robot.CurrentInspectionAreaId)
                return BadRequest("Robot is not in the same inspection area as the mission.");

            await installationService.AssertRobotIsOnSameInstallationAsMission(
                robot,
                missionDefinition
            );

            if (missionDefinition.Tasks == null)
                return NotFound("No mission tasks were found for the requested mission");

            var missionRun = new MissionRun
            {
                Id = Guid.NewGuid().ToString(),
                Name = missionDefinition.Name,
                Robot = robot,
                MissionId = missionDefinition.Id,
                RobotMissionId = missionDefinition.RobotMissionId,
                Status = MissionStatus.Queued,
                CreationTime = DateTime.UtcNow,
                Tasks = [.. missionDefinition.Tasks.Select((t) => t.ToMissionRunTask())],
                InstallationCode = missionDefinition.InstallationCode,
                InspectionArea = missionDefinition.InspectionArea,
            };

            if (missionRun.Tasks.Any())
            {
                missionRun.SetEstimatedTaskDuration();
            }

            try
            {
                if (
                    !await missionSchedulingService.CreateAndScheduleMissionRun(
                        missionRun.Robot,
                        missionRun
                    )
                )
                {
                    return StatusCode(
                        StatusCodes.Status409Conflict,
                        "Not able to start mission on the robot."
                    );
                }
            }
            catch (MissionRunNotFoundException e)
            {
                logger.LogError(
                    $"Mission run created but then not found for robot ID: {missionRun.Robot.Id}. Exception: {e.Message}"
                );
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    "Not able to create mission run. "
                );
            }

            return CreatedAtAction(nameof(Schedule), new { id = missionRun.Id }, missionRun);
        }

        /// <summary>
        ///     Deletes the mission run with the specified id from the isar queue and the database.
        /// </summary>
        [HttpPost]
        [Authorize(Policy = Role.User)]
        [Route("unschedule/{missionId}")]
        [ProducesResponseType(typeof(MissionRunResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<MissionRunResponse>> UnscheduleMissionRun(
            [FromRoute] string missionId
        )
        {
            var missionRun = await missionRunService.ReadById(missionId);
            if (missionRun is null)
            {
                return NotFound($"Mission run with id {missionId} not found");
            }

            if (!await missionSchedulingService.UnscheduleMission(missionRun))
            {
                logger.LogWarning(
                    "Mission run with id {missionRunId} could not be unscheduled.",
                    missionRun.Id
                );
                return StatusCode(
                    StatusCodes.Status409Conflict,
                    "Not able to unschedule mission run."
                );
            }

            logger.LogInformation(
                "Mission run with id {missionRunId} successfully unscheduled.",
                missionRun.Id
            );
            return Ok(new MissionRunResponse(missionRun));
        }

        /// <summary>
        ///     Deletes all queued mission runs on the specified robot from the isar queue
        ///     and the database.
        /// </summary>
        [HttpPost]
        [Authorize(Policy = Role.User)]
        [Route("unschedule-all/{robotId}")]
        [ProducesResponseType(typeof(IList<MissionRunResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<IList<MissionRunResponse>>> DeleteQueuedMissionRuns(
            [FromRoute] string robotId
        )
        {
            var queuedMissionRuns = await missionRunService.ReadAll(
                new MissionRunQueryStringParameters
                {
                    Statuses = [MissionStatus.Queued],
                    RobotId = robotId,
                }
            );

            var missionRunResponse = new List<MissionRunResponse>();

            foreach (var missionRun in queuedMissionRuns)
            {
                if (!await missionSchedulingService.UnscheduleMission(missionRun))
                {
                    missionRunResponse.Add(new MissionRunResponse(missionRun));
                    logger.LogWarning(
                        "Mission run with id {missionRunId} could not be unscheduled.",
                        missionRun.Id
                    );
                }
            }

            if (missionRunResponse.Count > 0)
            {
                return StatusCode(
                    StatusCodes.Status409Conflict,
                    "Some mission runs could not be unscheduled."
                );
            }
            return Ok(missionRunResponse);
        }
    }
}
