using System.Text.Json;
using Api.Controllers.Models;
using Api.Database.Models;
using Api.Services;
using Api.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [Route("installations/{installationCode}/missions/definitions")]
    public class MissionDefinitionController(
        ILogger<MissionDefinitionController> logger,
        IMissionDefinitionService missionDefinitionService,
        IInstallationService installationService,
        IAutoScheduleService autoScheduleService,
        IInspectionAreaService inspectionAreaService
    ) : ControllerBase
    {
        [HttpGet("auto-scheduled")]
        [Authorize(Policy = Role.Any)]
        public async Task<
            ActionResult<IList<AutoScheduleOccurrenceResponse>>
        > GetUpcomingAutoMissions([FromRoute] string installationCode)
        {
            return Ok(
                await autoScheduleService.ReadUpcoming(Sanitize.SanitizeUserInput(installationCode))
            );
        }

        /// <summary>
        ///     List all mission definitions in the installation
        /// </summary>
        /// <remarks>
        ///     <para> This query gets all mission definitions in the installation </para>
        /// </remarks>
        [HttpGet("")]
        [Authorize(Policy = Role.Any)]
        [ProducesResponseType(
            typeof(IEnumerable<MissionDefinitionResponse>),
            StatusCodes.Status200OK
        )]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<
            ActionResult<IEnumerable<MissionDefinitionResponse>>
        > GetMissionDefinitions([FromQuery] MissionDefinitionQueryStringParameters parameters)
        {
            var missionDefinitions = await missionDefinitionService.ReadAll(
                parameters,
                readOnly: true
            );

            var metadata = new
            {
                missionDefinitions.TotalCount,
                missionDefinitions.PageSize,
                missionDefinitions.CurrentPage,
                missionDefinitions.TotalPages,
                missionDefinitions.HasNext,
                missionDefinitions.HasPrevious,
            };

            Response.Headers.Append(
                QueryStringParameters.PaginationHeader,
                JsonSerializer.Serialize(metadata)
            );

            var missionDefinitionResponses = missionDefinitions.Select(
                m => new MissionDefinitionResponse(m)
            );
            return Ok(missionDefinitionResponses);
        }

        /// <summary>
        ///     Lookup mission definition by specified id.
        /// </summary>
        [HttpGet]
        [Authorize(Policy = Role.Any)]
        [Route("{id}")]
        [Route("/missions/definitions/{id}")]
        [ProducesResponseType(typeof(MissionDefinitionResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<
            ActionResult<MissionDefinitionResponse>
        > GetMissionDefinitionWithTasksById([FromRoute] string id)
        {
            var missionDefinition = await missionDefinitionService.ReadById(id, readOnly: true);
            if (missionDefinition == null)
            {
                return NotFound($"Could not find mission definition with id {id}");
            }
            var missionDefinitionResponse = new MissionDefinitionResponse(missionDefinition);
            return Ok(missionDefinitionResponse);
        }

        /// <summary>
        ///     List all available missions for the installation
        /// </summary>
        /// <remarks>
        ///     These missions are fetched based on your mission loader
        /// </remarks>
        [HttpGet]
        [Route("/missions/definitions/installation/{installationCode}")]
        [Authorize(Policy = Role.Any)]
        [ProducesResponseType(typeof(IList<MissionDefinitionResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        [ProducesResponseType(StatusCodes.Status502BadGateway)]
        [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
        public async Task<ActionResult<IList<MissionDefinitionResponse>>> GetAvailableMissions(
            [FromRoute] string installationCode
        )
        {
            IQueryable<MissionDefinition> missionDefinitions;
            try
            {
                missionDefinitions = await missionDefinitionService.ReadByInstallationCode(
                    installationCode
                );
            }
            catch (HttpRequestException e)
            {
                logger.LogError(e, "Error retrieving missions from Mission Loader");
                return StatusCode(StatusCodes.Status502BadGateway);
            }

            return Ok(missionDefinitions.Select((m) => new MissionDefinitionResponse(m)));
        }

        /// <summary>
        ///     Create a new mission definition
        /// </summary>
        /// <remarks>
        ///     <para> This query creates a new mission definition </para>
        /// </remarks>
        [HttpPost("")]
        [HttpPost("/missions/definitions")]
        [Authorize(Policy = Role.User)]
        [ProducesResponseType(typeof(MissionDefinition), StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<MissionDefinition>> Create(
            [FromBody] CreateMissionQuery customMissionQuery
        )
        {
            customMissionQuery = Sanitize.SanitizeUserInput(customMissionQuery);

            customMissionQuery.InstallationCode = customMissionQuery.InstallationCode.ToUpper();

            var installation = await installationService.ReadByInstallationCode(
                customMissionQuery.InstallationCode,
                readOnly: true
            );
            if (installation == null)
            {
                return NotFound(
                    $"Could not find installation with name {customMissionQuery.InstallationCode}"
                );
            }

            if (
                customMissionQuery.RobotMissionId is null
                && (customMissionQuery.Tasks == null || customMissionQuery.Tasks.Count == 0)
            )
                return BadRequest("A mission definition must contain at least one task");

            var missionTasks = customMissionQuery
                .Tasks.Select((task, index) => new TaskDefinition(task, index + 1))
                .ToList();

            var inspectionAreaForMission = customMissionQuery.RobotMissionId is not null
                ? await inspectionAreaService.ReadById(customMissionQuery.InspectionAreaId!)
                : await inspectionAreaService.TryFindInspectionAreaForMissionTasks(
                    missionTasks,
                    customMissionQuery.InstallationCode
                );
            if (inspectionAreaForMission == null)
            {
                return BadRequest("No inspection area found for the mission");
            }

            if (
                customMissionQuery.RobotMissionId is not null
                && !string.Equals(
                    inspectionAreaForMission.Installation.InstallationCode,
                    customMissionQuery.InstallationCode,
                    StringComparison.OrdinalIgnoreCase
                )
            )
                return BadRequest("The inspection area must belong to the mission installation");

            var newMissionDefinition = new MissionDefinition
            {
                Id = Guid.NewGuid().ToString(),
                Tasks = missionTasks,
                Name = customMissionQuery.Name,
                RobotMissionId = customMissionQuery.RobotMissionId,
                IsAdHoc = customMissionQuery.IsAdHoc,
                InstallationCode = customMissionQuery.InstallationCode,
                InspectionArea = inspectionAreaForMission,
            };
            await missionDefinitionService.Create(newMissionDefinition);
            return Ok(newMissionDefinition);
        }

        /// <summary>
        ///     Updates a mission definition in the database based on id
        /// </summary>
        /// <response code="200"> The mission definition was successfully updated </response>
        /// <response code="400"> The mission definition data is invalid </response>
        /// <response code="404"> There was no mission definition with the given ID in the database </response>
        [HttpPatch]
        [Authorize(Policy = Role.User)]
        [Route("{id}")]
        [Route("/missions/definitions/{id}")]
        [ProducesResponseType(typeof(MissionDefinitionResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<MissionDefinitionResponse>> UpdateMissionDefinitionById(
            [FromRoute] string id,
            [FromBody] UpdateMissionDefinitionQuery missionDefinitionQuery
        )
        {
            id = Sanitize.SanitizeUserInput(id);

            if (!ModelState.IsValid)
                return BadRequest("Invalid data.");

            var missionDefinition = await missionDefinitionService.ReadById(
                id,
                readOnly: false,
                accessMode: AccessMode.Write
            );
            if (missionDefinition == null)
                return NotFound($"Could not find mission definition with id '{id}'");

            logger.LogInformation(
                "Updating mission definition with id '{Id}'",
                missionDefinition.Id
            );

            if (missionDefinitionQuery.Name != null)
                missionDefinition.Name = missionDefinitionQuery.Name;

            if (missionDefinitionQuery.Comment != null)
                missionDefinition.Comment = missionDefinitionQuery.Comment;

            if (missionDefinitionQuery.Tasks != null)
            {
                if (missionDefinition.RobotMissionId is not null)
                    return BadRequest(
                        "Inspection tasks cannot be edited on a robot-stored mission"
                    );

                if (missionDefinitionQuery.Tasks.Count == 0)
                {
                    return BadRequest("A mission definition must contain at least one task");
                }

                missionDefinition.Tasks =
                [
                    .. missionDefinitionQuery.Tasks.Select(
                        (taskQuery, index) => new TaskDefinition(taskQuery, index + 1)
                    ),
                ];
                var inspectionAreaForMission =
                    await inspectionAreaService.TryFindInspectionAreaForMissionTasks(
                        missionDefinition.Tasks,
                        missionDefinition.InstallationCode
                    );
                if (inspectionAreaForMission == null)
                {
                    return BadRequest("No inspection area found for the mission tasks");
                }
                if (missionDefinition.InspectionArea.Id != inspectionAreaForMission.Id)
                {
                    missionDefinition.InspectionArea = inspectionAreaForMission;
                }
            }

            if (missionDefinitionQuery.SchedulingTimesCETperWeek is { } schedulingTimes)
                missionDefinition.AutoScheduleFrequency =
                    schedulingTimes.Count > 0
                        ? new AutoScheduleFrequency
                        {
                            SchedulingTimesCETperWeek =
                            [
                                .. schedulingTimes.Select(s => new TimeAndDay(
                                    s.DayOfWeek,
                                    s.TimeOfDay
                                )),
                            ],
                        }
                        : null;

            var updatedDefinition = await missionDefinitionService.Update(missionDefinition);
            if (missionDefinitionQuery.SchedulingTimesCETperWeek != null)
                await autoScheduleService.Reconcile(updatedDefinition);
            return new MissionDefinitionResponse(updatedDefinition);
        }

        /// <summary>
        ///     Updates a mission definition's IsDeprecated in the database based on id
        /// </summary>
        /// <response code="200"> The mission definition was successfully updated </response>
        /// <response code="400"> The mission definition data is invalid </response>
        /// <response code="404"> There was no mission definition with the given ID in the database </response>
        [HttpPut]
        [Authorize(Policy = Role.Admin)]
        [Route("{id}/is-deprecated")]
        [ProducesResponseType(typeof(MissionDefinitionResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<
            ActionResult<MissionDefinitionResponse>
        > UpdateMissionDefinitionIsDeprecatedById(
            [FromRoute] string id,
            [FromBody] UpdateMissionDefinitionIsDeprecatedQuery missionDefinitionIsDeprecatedQuery
        )
        {
            id = Sanitize.SanitizeUserInput(id);

            if (!ModelState.IsValid)
            {
                return BadRequest("Invalid data.");
            }

            var missionDefinition = await missionDefinitionService.ReadById(
                id,
                readOnly: false,
                accessMode: AccessMode.Write
            );
            if (missionDefinition == null)
            {
                return NotFound($"Could not find mission definition with id '{id}'");
            }
            logger.LogInformation(
                "Updating mission definition deprecation for id '{Id}'",
                missionDefinition.Id
            );
            missionDefinition.IsDeprecated = missionDefinitionIsDeprecatedQuery.IsDeprecated;
            var updatedDefinition = await missionDefinitionService.Update(missionDefinition);
            return new MissionDefinitionResponse(updatedDefinition);
        }

        /// <summary>
        ///     Deprecates the mission definition with the specified id.
        /// </summary>
        [HttpDelete]
        [Authorize(Policy = Role.Admin)]
        [Route("{id}")]
        [Route("/missions/definitions/{id}")]
        [ProducesResponseType(typeof(MissionDefinitionResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<MissionDefinitionResponse>> DeleteMissionDefinition(
            [FromRoute] string id
        )
        {
            id = Sanitize.SanitizeUserInput(id);

            var missionDefinition = await missionDefinitionService.Delete(id);
            if (missionDefinition is null)
            {
                return NotFound($"Mission definition with id {id} not found");
            }
            logger.LogInformation(
                "Deprecated mission definition with id '{Id}'",
                missionDefinition.Id
            );
            var missionDefinitionResponse = new MissionDefinitionResponse(missionDefinition);
            return Ok(missionDefinitionResponse);
        }

        /// <summary>
        ///     Skip a specific dated occurrence within the next 24 hours.
        /// </summary>
        [HttpPut]
        [Authorize(Policy = Role.User)]
        [Route("{missionDefinitionId}/skip-auto-mission")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> SkipAutoScheduledMissionRun(
            [FromRoute] string missionDefinitionId,
            [FromBody] SkipAutoMissionQuery skipAutoMissionQuery
        )
        {
            missionDefinitionId = Sanitize.SanitizeUserInput(missionDefinitionId);
            if (!ModelState.IsValid || skipAutoMissionQuery.ScheduledAt == default)
                return BadRequest(
                    "A scheduled timestamp is required. Refresh the schedule before skipping."
                );

            var missionDefinition = await missionDefinitionService.ReadById(
                missionDefinitionId,
                accessMode: AccessMode.Write
            );
            if (missionDefinition == null)
                return NotFound(
                    $"Could not find mission definition with id '{missionDefinitionId}'"
                );

            if (
                !await autoScheduleService.SkipOccurrence(
                    missionDefinition,
                    skipAutoMissionQuery.ScheduledAt
                )
            )
                return Conflict("This occurrence can no longer be skipped. Refresh the schedule.");
            return NoContent();
        }

        /// <summary>
        ///     Restore a skipped dated occurrence within the next 24 hours.
        /// </summary>
        [HttpDelete("{missionDefinitionId}/auto-schedule-skips/{skipId}")]
        [Authorize(Policy = Role.User)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult> UnskipAutoScheduledMissionRun(
            [FromRoute] string missionDefinitionId,
            [FromRoute] long skipId
        )
        {
            missionDefinitionId = Sanitize.SanitizeUserInput(missionDefinitionId);
            if (!ModelState.IsValid || skipId <= 0)
                return BadRequest(
                    "A positive skip ID is required. Refresh the schedule before undoing a skip."
                );

            var missionDefinition = await missionDefinitionService.ReadById(
                missionDefinitionId,
                accessMode: AccessMode.Write
            );
            if (missionDefinition == null)
            {
                return NotFound(
                    $"Could not find mission definition with id '{missionDefinitionId}'"
                );
            }

            if (!await autoScheduleService.UnskipOccurrence(missionDefinition, skipId))
                return Conflict("This skip can no longer be undone. Refresh the schedule.");
            return NoContent();
        }
    }
}
