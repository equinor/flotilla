using Api.Controllers.Models;
using Api.Services;
using Api.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [Route("installations/{installationCode}/return-to-home")]
    public class ReturnToHomeController(
        ILogger<ReturnToHomeController> logger,
        IRobotService robotService,
        IIsarService isarService
    ) : ControllerBase
    {
        /// <summary>
        ///     Sends the robots to their home.
        /// </summary>
        [HttpPost("schedule-return-to-home/{robotId}")]
        [Authorize(Policy = Role.User)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> ScheduleReturnToHomeMission([FromRoute] string robotId)
        {
            robotId = Sanitize.SanitizeUserInput(robotId);

            var robot = await robotService.ReadById(robotId, accessMode: AccessMode.Write);
            if (robot is null)
            {
                logger.LogWarning("Could not find robot with id {Id}", robotId);
                return NotFound();
            }

            await isarService.ReturnHome(robot);

            return NoContent();
        }
    }
}
