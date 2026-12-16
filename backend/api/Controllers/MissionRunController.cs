using System.Text.Json;
using Api.Controllers.Models;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [Route("missions/runs")]
    public class MissionRunController(IMissionRunService missionRunService) : ControllerBase
    {
        /// <summary>
        ///     List all mission runs in the Flotilla database
        /// </summary>
        /// <remarks>
        ///     <para> This query gets all mission runs </para>
        /// </remarks>
        [HttpGet("")]
        [Authorize(Policy = Role.Any)]
        [ProducesResponseType(typeof(IList<MissionRunResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<IList<MissionRunResponse>>> GetMissionRuns(
            [FromQuery] MissionRunQueryStringParameters parameters
        )
        {
            if (parameters.MaxCreationTime < parameters.MinCreationTime)
            {
                return BadRequest("Max CreationTime cannot be less than min CreationTime");
            }
            if (parameters.MaxStartTime < parameters.MinStartTime)
            {
                return BadRequest("Max StartTime cannot be less than min StartTime");
            }
            if (parameters.MaxEndTime < parameters.MinEndTime)
            {
                return BadRequest("Max EndTime cannot be less than min EndTime");
            }

            var missionRuns = await missionRunService.ReadAll(parameters, readOnly: true);

            var metadata = new
            {
                missionRuns.TotalCount,
                missionRuns.PageSize,
                missionRuns.CurrentPage,
                missionRuns.TotalPages,
                missionRuns.HasNext,
                missionRuns.HasPrevious,
            };

            Response.Headers.Append(
                QueryStringParameters.PaginationHeader,
                JsonSerializer.Serialize(metadata)
            );

            var missionRunResponses = missionRuns.Select(mission => new MissionRunResponse(
                mission
            ));
            return Ok(missionRunResponses);
        }

        /// <summary>
        ///     Lookup mission run by specified id.
        /// </summary>
        [HttpGet]
        [Authorize(Policy = Role.Any)]
        [Route("{id}")]
        [ProducesResponseType(typeof(MissionRunResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<MissionRunResponse>> GetMissionRunById([FromRoute] string id)
        {
            var missionRun = await missionRunService.ReadById(id, readOnly: true);
            if (missionRun == null)
            {
                return NotFound($"Could not find mission run with id {id}");
            }

            var missionRunResponse = new MissionRunResponse(missionRun);
            return Ok(missionRunResponse);
        }

        /// <summary>
        ///     Lookup mission run by specified id.
        /// </summary>
        [HttpGet]
        [Authorize(Policy = Role.Any)]
        [Route("task/{id}")]
        [ProducesResponseType(typeof(MissionRunResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<MissionRunResponse>> GetMissionRunByTaskId(
            [FromRoute] string id
        )
        {
            var missionRun = await missionRunService.ReadByTaskId(id, readOnly: true);
            if (missionRun == null)
            {
                return NotFound($"Could not find mission run with inspection with id {id}");
            }

            var missionRunResponse = new MissionRunResponse(missionRun);
            return Ok(missionRunResponse);
        }
    }
}
