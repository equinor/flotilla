using Api.Controllers.Models;
using Api.Database.Models;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [Route("installations/{installationCode}/inspectionAreas")]
    public class InspectionAreaController(
        ILogger<InspectionAreaController> logger,
        IInspectionAreaService inspectionAreaService,
        IInstallationService installationService,
        IPlantService plantService,
        IMissionDefinitionService missionDefinitionService
    ) : ControllerBase
    {
        /// <summary>
        /// List all inspection areas in the installation
        /// </summary>
        /// <remarks>
        /// <para> This query gets all inspection areas in the installation </para>
        /// </remarks>
        [HttpGet]
        [Authorize(Policy = Role.Any)]
        [ProducesResponseType(typeof(IList<InspectionAreaResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<IList<InspectionAreaResponse>>> GetInspectionAreas()
        {
            var inspectionAreas = await inspectionAreaService.ReadAll(readOnly: true);
            var inspectionAreaResponses = inspectionAreas
                .Select(d => new InspectionAreaResponse(d))
                .ToList();
            return Ok(inspectionAreaResponses);
        }

        /// <summary>
        /// List all inspection areas in the specified installation
        /// </summary>
        /// <remarks>
        /// <para> This query gets all inspection areas in specified installation</para>
        /// </remarks>
        [HttpGet("/inspectionAreas/installation/{installationCode}")]
        [Authorize(Policy = Role.Any)]
        [ProducesResponseType(typeof(IList<InspectionAreaResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<
            ActionResult<IList<InspectionAreaResponse>>
        > GetInspectionAreasByInstallationCode([FromRoute] string installationCode)
        {
            var inspectionAreas = await inspectionAreaService.ReadByInstallation(
                installationCode,
                readOnly: true
            );
            var inspectionAreaResponses = inspectionAreas
                .Select(d => new InspectionAreaResponse(d))
                .ToList();
            return Ok(inspectionAreaResponses);
        }

        /// <summary>
        /// Lookup inspection area by specified id.
        /// </summary>
        [HttpGet]
        [Authorize(Policy = Role.Any)]
        [Route("{id}")]
        [ProducesResponseType(typeof(InspectionAreaResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<InspectionAreaResponse>> GetInspectionAreaById(
            [FromRoute] string id
        )
        {
            var inspectionArea = await inspectionAreaService.ReadById(id, readOnly: true);
            if (inspectionArea == null)
                return NotFound($"Could not find inspection area with id {id}");
            return Ok(new InspectionAreaResponse(inspectionArea));
        }

        /// <summary>
        /// Lookup all the mission definitions related to a inspection area
        /// </summary>
        [HttpGet]
        [Authorize(Policy = Role.Any)]
        [Route("{inspectionAreaId}/mission-definitions")]
        [ProducesResponseType(typeof(MissionDefinitionResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<
            ActionResult<IList<MissionDefinitionResponse>>
        > GetMissionDefinitionsInInspectionArea([FromRoute] string inspectionAreaId)
        {
            var inspectionArea = await inspectionAreaService.ReadById(
                inspectionAreaId,
                readOnly: true
            );
            if (inspectionArea == null)
                return NotFound($"Could not find inspection area with id {inspectionAreaId}");

            var missionDefinitions = await missionDefinitionService.ReadByInspectionAreaId(
                inspectionArea.Id,
                readOnly: true
            );
            var missionDefinitionResponses = missionDefinitions
                .FindAll(m => !m.IsDeprecated)
                .Select(m => new MissionDefinitionResponse(m));
            return Ok(missionDefinitionResponses);
        }

        /// <summary>
        /// Update the inspection area json polygon
        /// </summary>
        [HttpPatch]
        [Authorize(Policy = Role.User)]
        [Route("{inspectionAreaId}/area-polygon")]
        [Route("/inspectionAreas/{inspectionAreaId}/area-polygon")]
        [ProducesResponseType(typeof(ActionResult<InspectionArea>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<InspectionArea>> UpdateInspectionAreaJsonPolygon(
            [FromRoute] string inspectionAreaId,
            [FromBody] AreaPolygon areaPolygonJson
        )
        {
            var inspectionArea = await inspectionAreaService.ReadById(
                inspectionAreaId,
                readOnly: true
            );
            if (inspectionArea == null)
                return NotFound($"Could not find inspection area with id {inspectionAreaId}");

            inspectionArea.AreaPolygon = areaPolygonJson;
            var updatedInspectionArea = await inspectionAreaService.Update(inspectionArea);
            return Ok(inspectionArea);
        }

        /// <summary>
        /// Add a new inspection area
        /// </summary>
        /// <remarks>
        /// <para> This query adds a new inspection area to the database </para>
        /// </remarks>
        [HttpPost]
        [Authorize(Policy = Role.Admin)]
        [ProducesResponseType(typeof(InspectionAreaResponse), StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<ActionResult<InspectionAreaResponse>> Create(
            [FromBody] CreateInspectionAreaQuery inspectionArea
        )
        {
            logger.LogInformation("Creating new inspection area");
            var existingInstallation = await installationService.ReadByInstallationCode(
                inspectionArea.InstallationCode,
                readOnly: true
            );
            if (existingInstallation == null)
            {
                return NotFound(
                    $"Could not find installation with name {inspectionArea.InstallationCode}"
                );
            }
            var existingPlant = await plantService.ReadByInstallationAndPlantCode(
                existingInstallation,
                inspectionArea.PlantCode,
                readOnly: true
            );
            if (existingPlant == null)
            {
                return NotFound($"Could not find plant with name {inspectionArea.PlantCode}");
            }
            var existingInspectionArea =
                await inspectionAreaService.ReadByInstallationAndPlantAndName(
                    existingInstallation,
                    existingPlant,
                    inspectionArea.Name,
                    readOnly: true
                );
            if (existingInspectionArea != null)
            {
                logger.LogInformation(
                    "An inspection area for given name and inspection area already exists"
                );
                return BadRequest("InspectionArea already exists");
            }

            var newInspectionArea = await inspectionAreaService.Create(inspectionArea);
            logger.LogInformation(
                "Succesfully created new inspection area with id '{inspectionAreaId}'",
                newInspectionArea.Id
            );
            return CreatedAtAction(
                nameof(GetInspectionAreaById),
                new
                {
                    installationCode = newInspectionArea.Installation.InstallationCode,
                    id = newInspectionArea.Id,
                },
                new InspectionAreaResponse(newInspectionArea)
            );
        }

        /// <summary>
        /// Deletes the inspection area with the specified id from the database.
        /// </summary>
        [HttpDelete]
        [Authorize(Policy = Role.Admin)]
        [Route("{id}")]
        [ProducesResponseType(typeof(InspectionAreaResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<InspectionAreaResponse>> DeleteInspectionArea(
            [FromRoute] string id
        )
        {
            var inspectionArea = await inspectionAreaService.Delete(id);
            if (inspectionArea is null)
                return NotFound($"InspectionArea with id {id} not found");
            return Ok(new InspectionAreaResponse(inspectionArea));
        }
    }
}
