using Api.Controllers.Models;
using Api.Database.Models;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [Route("installations/{installationCode}/plants")]
    public class PlantController(
        ILogger<PlantController> logger,
        IPlantService plantService,
        IInstallationService installationService
    ) : ControllerBase
    {
        /// <summary>
        /// List all plants in the installation
        /// </summary>
        /// <remarks>
        /// <para> This query gets all plants in the installation </para>
        /// </remarks>
        [HttpGet]
        [Authorize(Policy = Role.Any)]
        [ProducesResponseType(typeof(IList<Plant>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<IList<Plant>>> GetPlants()
        {
            var plants = await plantService.ReadAll(readOnly: true);
            return Ok(plants);
        }

        /// <summary>
        /// Lookup plant by specified id.
        /// </summary>
        [HttpGet]
        [Authorize(Policy = Role.Any)]
        [Route("{id}")]
        [ProducesResponseType(typeof(Plant), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<Plant>> GetPlantById([FromRoute] string id)
        {
            var plant = await plantService.ReadById(id, readOnly: true);
            if (plant == null)
                return NotFound($"Could not find plant with id {id}");
            return Ok(plant);
        }

        /// <summary>
        /// Add a new plant
        /// </summary>
        /// <remarks>
        /// <para> This query adds a new plant to the database </para>
        /// </remarks>
        [HttpPost]
        [Authorize(Policy = Role.Admin)]
        [ProducesResponseType(typeof(Plant), StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<Plant>> Create([FromBody] CreatePlantQuery plant)
        {
            logger.LogInformation("Creating new plant");
            var existingInstallation = await installationService.ReadByInstallationCode(
                plant.InstallationCode,
                readOnly: true
            );
            if (existingInstallation == null)
            {
                return NotFound(
                    $"Installation with installation code {plant.InstallationCode} not found"
                );
            }
            var existingPlant = await plantService.ReadByInstallationAndPlantCode(
                existingInstallation,
                plant.PlantCode,
                readOnly: true
            );
            if (existingPlant != null)
            {
                logger.LogInformation("A plant for given name and plant already exists");
                return BadRequest("Plant already exists");
            }

            var newPlant = await plantService.Create(plant);
            logger.LogInformation("Succesfully created new plant with id '{plantId}'", newPlant.Id);
            return CreatedAtAction(
                nameof(GetPlantById),
                new { installationCode = newPlant.Installation.InstallationCode, id = newPlant.Id },
                newPlant
            );
        }

        /// <summary>
        /// Deletes the plant with the specified id from the database.
        /// </summary>
        [HttpDelete]
        [Authorize(Policy = Role.Admin)]
        [Route("{id}")]
        [ProducesResponseType(typeof(Plant), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<Plant>> DeletePlant([FromRoute] string id)
        {
            var plant = await plantService.Delete(id);
            if (plant is null)
                return NotFound($"Plant with id {id} not found");
            return Ok(plant);
        }
    }
}
