using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Api.Authentication;
using Api.Controllers.Models;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;

namespace Api.Controllers
{
    [ApiController]
    [Route("dashboard/sara/api/inspection-record")]
    [Authorize(
        AuthenticationSchemes = DashboardDeviceAuthenticationHandler.SchemeName,
        Policy = Role.Any
    )]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class DashboardInspectionController(
        IDashboardApiClient client,
        IAccessRoleService accessRoleService
    ) : ControllerBase
    {
        public const string ScopeHeader = "X-Inspection-Installation-Scope";
        private const string InspectionPath = "api/inspection-record";

        [HttpGet]
        public async Task<IActionResult> List(
            [FromQuery] DashboardInspectionQuery query,
            CancellationToken cancellationToken
        )
        {
            var scope = await GetScope();
            string installation = query.InstallationCode.ToUpperInvariant();
            if (!scope.Contains(installation, StringComparer.Ordinal))
                return Forbid();
            if (query.MinCreationTime > query.MaxCreationTime)
                return BadRequest("MaxCreationTime cannot be before MinCreationTime.");

            var parameters = new Dictionary<string, StringValues>
            {
                ["InstallationCode"] = installation,
                ["InstallationScope"] = scope,
                ["PageNumber"] = query.PageNumber.ToString(CultureInfo.InvariantCulture),
                ["PageSize"] = query.PageSize.ToString(CultureInfo.InvariantCulture),
                ["InspectionIds"] = query.InspectionIds,
                ["AnalysisTypes"] = query.AnalysisTypes,
            };
            if (query.Tag is not null)
                parameters["Tag"] = query.Tag;
            if (query.MinCreationTime is { } min)
                parameters["MinCreationTime"] = min.ToString("O", CultureInfo.InvariantCulture);
            if (query.MaxCreationTime is { } max)
                parameters["MaxCreationTime"] = max.ToString("O", CultureInfo.InvariantCulture);

            return await Read(
                QueryHelpers.AddQueryString(InspectionPath, parameters),
                scope,
                installation,
                isList: true,
                cancellationToken
            );
        }

        [HttpGet("id/{id:guid}")]
        public async Task<IActionResult> ById(Guid id, CancellationToken cancellationToken)
        {
            var scope = await GetScope();
            return await Read(
                ScopedPath($"{InspectionPath}/id/{id:D}", scope),
                scope,
                installation: null,
                isList: false,
                cancellationToken
            );
        }

        [HttpGet("inspection-id/{inspectionId}")]
        public async Task<IActionResult> ByInspectionId(
            [RegularExpression("^[A-Za-z0-9_-]{1,200}$")] string inspectionId,
            CancellationToken cancellationToken
        )
        {
            var scope = await GetScope();
            return await Read(
                ScopedPath(
                    $"{InspectionPath}/inspection-id/{Uri.EscapeDataString(inspectionId)}",
                    scope
                ),
                scope,
                installation: null,
                isList: false,
                cancellationToken
            );
        }

        private async Task<string[]> GetScope() =>
            (await accessRoleService.GetAllowedInstallationCodes(AccessMode.Read))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();

        private static string ScopedPath(string path, string[] scope) =>
            QueryHelpers.AddQueryString(
                path,
                new Dictionary<string, StringValues> { ["InstallationScope"] = scope }
            );

        private async Task<IActionResult> Read(
            string path,
            string[] scope,
            string? installation,
            bool isList,
            CancellationToken cancellationToken
        )
        {
            using var response = await client.Get(DashboardApiClient.Sara, path, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return NotFound();
            if (!response.IsSuccessStatusCode)
                throw new DashboardDependencyException(
                    "SARA could not provide dashboard inspections. Check application access and availability."
                );
            // Older SARA deployments ignore unknown query parameters. Never accept
            // analysis data unless SARA confirms it applied the device's narrower scope.
            if (
                !response.Headers.TryGetValues(ScopeHeader, out var appliedScopes)
                || !appliedScopes.SequenceEqual([string.Join(',', scope)])
            )
                throw new DashboardDependencyException(
                    "SARA did not confirm the requested dashboard installation scope."
                );

            JsonDocument document;
            try
            {
                document = await JsonDocument.ParseAsync(
                    await response.Content.ReadAsStreamAsync(cancellationToken),
                    cancellationToken: cancellationToken
                );
            }
            catch (JsonException exception)
            {
                throw new DashboardDependencyException(
                    "SARA returned an invalid inspection response.",
                    exception
                );
            }
            using (document)
            {
                var root = document.RootElement;
                if (isList)
                {
                    if (
                        root.ValueKind != JsonValueKind.Object
                        || !root.TryGetProperty("items", out var items)
                        || items.ValueKind != JsonValueKind.Array
                        || items.EnumerateArray().Any(item => !InScope(item, scope, installation))
                    )
                        throw new DashboardDependencyException(
                            "SARA returned inspections outside the requested installation scope."
                        );
                }
                else if (!InScope(root, scope, installation))
                    throw new DashboardDependencyException(
                        "SARA returned an inspection outside the requested installation scope."
                    );
                return Ok(root.Clone());
            }
        }

        private static bool InScope(JsonElement record, string[] scope, string? installation) =>
            record.ValueKind == JsonValueKind.Object
            && record.TryGetProperty("installationCode", out var value)
            && value.ValueKind == JsonValueKind.String
            && value.GetString() is { } code
            && scope.Contains(code, StringComparer.OrdinalIgnoreCase)
            && (
                installation is null
                || string.Equals(installation, code, StringComparison.OrdinalIgnoreCase)
            );
    }
}
