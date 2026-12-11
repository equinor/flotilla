using Api.Controllers.Models;
using Api.Database.Models;
using Api.Services;
using Api.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [Route("installations/{installationCode}/robots")]
    public class RobotController(
        ILogger<RobotController> logger,
        IRobotService robotService,
        IIsarService isarService,
        IInspectionAreaService inspectionAreaService,
        IErrorHandlingService errorHandlingService
    ) : ControllerBase
    {
        /// <summary>
        ///     List all robots on the installation.
        /// </summary>
        /// <remarks>
        ///     <para> This query gets all robots on the installation </para>
        /// </remarks>
        [HttpGet]
        [Authorize(Policy = Role.Any)]
        [ProducesResponseType(typeof(IList<RobotResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<IList<RobotResponse>>> GetRobots()
        {
            var robots = await robotService.ReadAll(readOnly: true);
            var robotResponses = robots.Select(robot => new RobotResponse(robot));
            return Ok(robotResponses);
        }

        /// <summary>
        ///     List all robots on the given installation.
        /// </summary>
        /// <remarks>
        ///     <para> This query gets all robots, filtered by installation </para>
        /// </remarks>
        [HttpGet]
        [Route("/robots/installation-code/{installationCode}")]
        [Authorize(Policy = Role.Any)]
        [ProducesResponseType(typeof(IList<RobotResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<IList<RobotResponse>>> GetRobotsByInstallation(
            string installationCode
        )
        {
            var robots = await robotService.ReadRobotsForInstallation(
                installationCode,
                readOnly: true
            );
            var robotResponses = robots.Select(robot => new RobotResponse(robot));
            return Ok(robotResponses);
        }

        /// <summary>
        ///     Gets the robot with the specified id
        /// </summary>
        /// <remarks>
        ///     <para> This query gets the robot with the specified id </para>
        /// </remarks>
        [HttpGet]
        [Authorize(Policy = Role.Any)]
        [Route("{id}")]
        [ProducesResponseType(typeof(RobotResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<RobotResponse>> GetRobotById([FromRoute] string id)
        {
            id = Sanitize.SanitizeUserInput(id);

            logger.LogInformation("Getting robot with id={Id}", id);
            var robot = await robotService.ReadById(id, readOnly: true);
            if (robot == null)
            {
                logger.LogWarning("Could not find robot with id={Id}", id);
                return NotFound();
            }

            var robotResponse = new RobotResponse(robot);
            logger.LogInformation("Successful GET of robot with id={id}", id);
            return Ok(robotResponse);
        }

        /// <summary>
        ///     Updates deprecated field of a robot in the database
        /// </summary>
        /// <remarks>
        /// </remarks>
        /// <response code="200"> The robot was successfully updated </response>
        /// <response code="404"> There was no robot with the given ID in the database </response>
        [HttpPut]
        [Authorize(Policy = Role.Admin)]
        [Route("{id}/deprecated/{deprecated}")]
        [ProducesResponseType(typeof(RobotResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<RobotResponse>> UpdateRobotDeprecated(
            [FromRoute] string id,
            [FromRoute] bool deprecated
        )
        {
            id = Sanitize.SanitizeUserInput(id);

            logger.LogInformation(
                "Updating deprecated on robot with id={Id} to deprecated={Deprecated}",
                id,
                deprecated
            );

            var robot = await robotService.ReadById(id, readOnly: true);
            if (robot == null)
            {
                string errorMessage = $"No robot with id: {id} could be found";
                logger.LogError("{Message}", errorMessage);
                return NotFound(errorMessage);
            }

            await robotService.UpdateDeprecated(id, deprecated);
            robot.Deprecated = deprecated;

            var robotResponse = new RobotResponse(robot);
            logger.LogInformation("Successful updated deprecated on robot to database");

            return Ok(robotResponse);
        }

        /// <summary>
        ///     Updates current inspection area field of a robot in the database
        /// </summary>
        /// <remarks>
        /// </remarks>
        /// <response code="200"> The current inspection area was successfully updated </response>
        /// <response code="404"> There was no robot with the given ID in the database </response>
        [HttpPatch]
        [Authorize(Policy = Role.Admin)]
        [Route("{id}/currentInspectionArea/{currentInspectionAreaId}")]
        [ProducesResponseType(typeof(RobotResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<RobotResponse>> UpdateRobotCurrentInspectionArea(
            [FromRoute] string id,
            [FromRoute] string currentInspectionAreaId
        )
        {
            id = Sanitize.SanitizeUserInput(id);
            currentInspectionAreaId = Sanitize.SanitizeUserInput(currentInspectionAreaId);

            logger.LogInformation(
                "Updating current inspection area with id {currentInspectionAreaId} on robot with id={Id}",
                currentInspectionAreaId,
                id
            );

            var robot = await robotService.ReadById(id);
            if (robot == null)
            {
                string errorMessage = $"No robot with id: {id} could be found";
                logger.LogError("{Message}", errorMessage);
                return NotFound(errorMessage);
            }

            var inspectionArea = await inspectionAreaService.ReadById(currentInspectionAreaId);

            if (inspectionArea == null)
                return NotFound($"No inspection area with ID {currentInspectionAreaId} was found");

            await robotService.UpdateCurrentInspectionAreaId(id, inspectionArea.Id);
            robot.CurrentInspectionAreaId = inspectionArea.Id;

            var robotResponse = new RobotResponse(robot);
            logger.LogInformation("Successful updated current inspection area on robot");

            return Ok(robotResponse);
        }

        /// <summary>
        ///     Deletes the robot with the specified id from the database
        /// </summary>
        [HttpDelete]
        [Authorize(Policy = Role.Admin)]
        [Route("{id}")]
        [ProducesResponseType(typeof(MissionRun), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<RobotResponse>> DeleteRobot([FromRoute] string id)
        {
            id = Sanitize.SanitizeUserInput(id);

            logger.LogInformation("Deleting robot with id={Id}", id);

            var robot = await robotService.Delete(id);
            if (robot is null)
            {
                return NotFound($"Robot with id {id} not found");
            }
            var robotResponse = new RobotResponse(robot);
            return Ok(robotResponse);
        }

        /// <summary>
        ///     Stops the current mission on a robot
        /// </summary>
        /// <remarks>
        ///     <para> This query stops the current mission for a given robot </para>
        /// </remarks>
        [HttpPost]
        [Authorize(Policy = Role.User)]
        [Route("{robotId}/stop/")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> StopMission([FromRoute] string robotId)
        {
            robotId = Sanitize.SanitizeUserInput(robotId);

            var robot = await robotService.ReadById(robotId, accessMode: AccessMode.Write);
            if (robot == null)
            {
                logger.LogWarning("Could not find robot with id={Id}", robotId);
                return NotFound();
            }

            try
            {
                await isarService.StopMission(robot);
            }
            catch (HttpRequestException e)
            {
                const string Message = "Error connecting to ISAR while stopping mission";
                logger.LogError(e, "{Message}", Message);
                await errorHandlingService.HandleLosingConnectionToIsar(robot.Id);
                return StatusCode(StatusCodes.Status502BadGateway, Message);
            }
            catch (MissionStoppedException e)
            {
                logger.LogWarning("Error while stopping ISAR mission: {e}", e.Message);
                return StatusCode(StatusCodes.Status200OK, $"Mission was already stopped");
            }
            catch (MissionNotFoundException)
            {
                logger.LogWarning($"No mission was runnning for robot {robot.Id}");
                await robotService.UpdateCurrentMissionId(robotId, null);
            }

            return NoContent();
        }

        /// <summary>
        ///     Pause the current mission on a robot
        /// </summary>
        /// <remarks>
        ///     <para> This query pauses the current mission for a robot </para>
        /// </remarks>
        [HttpPost]
        [Authorize(Policy = Role.User)]
        [Route("{robotId}/pause/")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> PauseMission([FromRoute] string robotId)
        {
            robotId = Sanitize.SanitizeUserInput(robotId);

            var robot = await robotService.ReadById(robotId, accessMode: AccessMode.Write);
            if (robot == null)
            {
                logger.LogWarning("Could not find robot with id={Id}", robotId);
                return NotFound();
            }

            try
            {
                await isarService.PauseMission(robot);
            }
            catch (HttpRequestException e)
            {
                const string Message = "Error connecting to ISAR while pausing mission";
                logger.LogError(e, "{Message}", Message);
                await errorHandlingService.HandleLosingConnectionToIsar(robot.Id);
                return StatusCode(StatusCodes.Status502BadGateway, Message);
            }

            return NoContent();
        }

        /// <summary>
        ///     Resume paused mission on a robot
        /// </summary>
        /// <remarks>
        ///     <para> This query resumes the currently paused mission for a robot </para>
        /// </remarks>
        [HttpPost]
        [Authorize(Policy = Role.User)]
        [Route("{robotId}/resume/")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> ResumeMission([FromRoute] string robotId)
        {
            robotId = Sanitize.SanitizeUserInput(robotId);

            var robot = await robotService.ReadById(robotId, accessMode: AccessMode.Write);
            if (robot == null)
            {
                logger.LogWarning("Could not find robot with id={Id}", robotId);
                return NotFound();
            }

            try
            {
                await isarService.ResumeMission(robot);
            }
            catch (HttpRequestException e)
            {
                const string Message = "Error connecting to ISAR while resuming mission";
                logger.LogError(e, "{Message}", Message);
                await errorHandlingService.HandleLosingConnectionToIsar(robot.Id);
                return StatusCode(StatusCodes.Status502BadGateway, Message);
            }

            return NoContent();
        }

        /// <summary>
        ///     Resume paused mission on a robot
        /// </summary>
        /// <remarks>
        ///     <para> This query resumes the currently paused mission for a robot </para>
        /// </remarks>
        [HttpPost]
        [Authorize(Policy = Role.User)]
        [Route("{robotId}/release-intervention-needed")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> ReleaseInterventionNeeded([FromRoute] string robotId)
        {
            robotId = Sanitize.SanitizeUserInput(robotId);
            var robot = await robotService.ReadById(robotId, accessMode: AccessMode.Write);
            if (robot == null)
            {
                logger.LogWarning("Could not find robot with id={Id}", robotId);
                return NotFound("Robot not found");
            }

            try
            {
                await isarService.ReleaseInterventionNeeded(robot.IsarUri);
            }
            catch (HttpRequestException e)
            {
                const string Message =
                    "Error connecting to ISAR while releasing intervention needed";
                logger.LogError(e, "{Message}", Message);
                await errorHandlingService.HandleLosingConnectionToIsar(robot.Id);
                return StatusCode(StatusCodes.Status500InternalServerError, Message);
            }

            return NoContent();
        }
    }
}
