using Api.Authentication;
using Api.Controllers.Models;
using Api.Services;
using Api.Services.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [Route("auth/devices")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class DashboardDeviceController(
        IDashboardDeviceService devices,
        IAccessRoleService accessRoleService,
        IConfiguration configuration,
        ILogger<DashboardDeviceController> logger
    ) : ControllerBase
    {
        [HttpPost]
        [Authorize(Policy = Role.Admin)]
        public async Task<ActionResult<IssuedDashboardDeviceResponse>> Issue(
            CreateDashboardDeviceQuery query,
            CancellationToken cancellationToken
        )
        {
            if (!configuration.GetValue<bool>(DashboardDeviceAuthenticationHandler.EnabledKey))
                return NotFound();
            try
            {
                return StatusCode(
                    StatusCodes.Status201Created,
                    await devices.Issue(query, cancellationToken)
                );
            }
            catch (ArgumentException e)
            {
                logger.LogWarning("Rejected dashboard credential issuance: {Reason}", e.Message);
                return BadRequest(e.Message);
            }
        }

        [HttpGet]
        [Authorize(Policy = Role.Admin)]
        public async Task<ActionResult<List<DashboardDeviceResponse>>> ReadAll(
            CancellationToken cancellationToken
        )
        {
            if (!configuration.GetValue<bool>(DashboardDeviceAuthenticationHandler.EnabledKey))
                return NotFound();
            return Ok(await devices.ReadAll(cancellationToken));
        }

        [HttpDelete("{id:guid}")]
        [Authorize(Policy = Role.Admin)]
        public async Task<ActionResult> Revoke(Guid id, CancellationToken cancellationToken)
        {
            if (!configuration.GetValue<bool>(DashboardDeviceAuthenticationHandler.EnabledKey))
                return NotFound();
            return await devices.Revoke(id, cancellationToken) ? NoContent() : NotFound();
        }

        // Explicit scheme selection keeps device credentials out of all existing user endpoints.
        [HttpGet("me")]
        [Authorize(
            AuthenticationSchemes = DashboardDeviceAuthenticationHandler.SchemeName,
            Policy = Role.Any
        )]
        public async Task<ActionResult<UserRoles>> GetAccessRoles()
        {
            return Ok(await accessRoleService.GetUserRoles());
        }
    }
}
