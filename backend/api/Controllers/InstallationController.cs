using Api.Controllers.Models;
using Api.Database.Models;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [Route("installations")]
    public class InstallationController(
        ILogger<InstallationController> logger,
        IInstallationService installationService
    ) : ControllerBase
    {
        /// <summary>
        /// List all installations the user has access to
        /// </summary>
        /// <remarks>
        /// <para> This query gets all installations the user has access to </para>
        /// </remarks>
        [HttpGet]
        [Authorize(Policy = Role.Any)]
        [ProducesResponseType(typeof(IList<Installation>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<IList<Installation>>> GetInstallations()
        {
            var installations = await installationService.ReadAll(readOnly: true);
            return Ok(installations);
        }

        /// <summary>
        /// Lookup installation by specified installation code.
        /// </summary>
        [HttpGet]
        [Authorize(Policy = Role.Any)]
        [Route("{installationCode}")]
        [ProducesResponseType(typeof(Installation), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<Installation>> GetInstallationByCode(
            [FromRoute] string installationCode
        )
        {
            var installation = await installationService.ReadByInstallationCode(
                installationCode,
                readOnly: true
            );
            if (installation == null)
                return NotFound($"Could not find installation with code {installationCode}");
            return Ok(installation);
        }

        /// <summary>
        /// Add a new installation
        /// </summary>
        /// <remarks>
        /// <para> This query adds a new installation to the database </para>
        /// </remarks>
        [HttpPost]
        [Authorize(Policy = Role.Admin)]
        [ProducesResponseType(typeof(Installation), StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<Installation>> Create(
            [FromBody] CreateInstallationQuery installation
        )
        {
            logger.LogInformation("Creating new installation");
            var existingInstallation = await installationService.ReadByInstallationCode(
                installation.InstallationCode,
                readOnly: true
            );
            if (existingInstallation != null)
            {
                logger.LogInformation(
                    "An installation for given name and installation already exists"
                );
                return BadRequest("Installation already exists");
            }

            var newInstallation = await installationService.Create(installation);
            logger.LogInformation(
                "Succesfully created new installation with id '{installationId}'",
                newInstallation.Id
            );
            return CreatedAtAction(
                nameof(GetInstallationByCode),
                new { installationCode = newInstallation.InstallationCode },
                newInstallation
            );
        }

        /// <summary>
        /// Deletes the installation with the specified id from the database.
        /// </summary>
        [HttpDelete]
        [Authorize(Policy = Role.Admin)]
        [Route("{id}")]
        [ProducesResponseType(typeof(Installation), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<ActionResult<Installation>> DeleteInstallation([FromRoute] string id)
        {
            var installation = await installationService.Delete(id);
            if (installation is null)
                return NotFound($"Installation with id {id} not found");
            return Ok(installation);
        }
    }
}
