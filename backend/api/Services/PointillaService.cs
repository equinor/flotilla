using System.Text.Json;
using Api.Authentication;
using Api.Services.Models;
using Api.Utilities;
using Microsoft.Identity.Abstractions;

namespace Api.Services
{
    public interface IPointillaService
    {
        public Task<PointillaMapResponse?> GetFloorMap(string plantCode, string floorId);
        public Task<List<PointillaMapResponse>?> GetMap(string plantCode);
        public Task<byte[]?> GetMapTiles(
            string plantCode,
            string floorId,
            int zoomLevel,
            int x,
            int y
        );
    }

    public class PointillaService(
        ILogger<PointillaService> logger,
        IDownstreamApi pointillaApi,
        IDashboardApiClient dashboardApi,
        IHttpContextAccessor httpContextAccessor
    ) : IPointillaService
    {
        public const string ServiceName = "PointillaApi";

        public async Task<PointillaMapResponse?> GetFloorMap(string plantCode, string floorId)
        {
            string relativePath =
                $"Map/{Uri.EscapeDataString(plantCode)}/{Uri.EscapeDataString(floorId)}";
            using var response = await Get(relativePath);

            try
            {
                var mapInfo = await response.Content.ReadFromJsonAsync<PointillaMapResponse>();
                ValidatePlant(plantCode, [mapInfo]);

                logger.LogInformation("Successfully fetched available images from Pointilla");
                return mapInfo;
            }
            catch (JsonException ex)
            {
                logger.LogError(ex, "Failed to deserialize map information from Pointilla");
                throw new JsonException("Failed to deserialize map information from Pointilla");
            }
        }

        public async Task<List<PointillaMapResponse>?> GetMap(string plantCode)
        {
            plantCode = Sanitize.SanitizeUserInput(plantCode);
            string relativePath = $"Map/{Uri.EscapeDataString(plantCode)}";
            using var response = await Get(relativePath);

            try
            {
                var mapInfo = await response.Content.ReadFromJsonAsync<
                    List<PointillaMapResponse>
                >();

                if (mapInfo == null || mapInfo.Count == 0)
                {
                    logger.LogWarning("No map information found for plant {PlantCode}", plantCode);
                    return null;
                }
                ValidatePlant(plantCode, mapInfo);
                logger.LogInformation("Successfully fetched available images from Pointilla");
                return mapInfo;
            }
            catch (JsonException ex)
            {
                logger.LogError(ex, "Failed to deserialize map information from Pointilla");
                throw new JsonException("Failed to deserialize map information from Pointilla");
            }
        }

        public async Task<byte[]?> GetMapTiles(
            string plantCode,
            string floorId,
            int zoomLevel,
            int x,
            int y
        )
        {
            string relativePath =
                $"Map/tiles/{Uri.EscapeDataString(plantCode)}/{Uri.EscapeDataString(floorId)}/{zoomLevel}/{x}/{y}";
            using var response = await Get(relativePath);
            if (response.Content.Headers.ContentType?.MediaType != "image/png")
                throw new InvalidOperationException(
                    $"Unexpected content type: {response.Content.Headers.ContentType}"
                );

            byte[] png = await response.Content.ReadAsByteArrayAsync();
            return png;
        }

        private bool IsDevice =>
            httpContextAccessor.HttpContext?.User is { } user
            && DashboardDeviceAuthenticationHandler.IsDevice(user);

        private async Task<HttpResponseMessage> Get(string path)
        {
            var cancellationToken = httpContextAccessor.HttpContext?.RequestAborted
                ?? CancellationToken.None;
            var response = IsDevice
                ? await dashboardApi.Get(DashboardApiClient.Pointilla, path, cancellationToken)
                : await pointillaApi.CallApiForUserAsync(
                    ServiceName,
                    options =>
                    {
                        options.HttpMethod = HttpMethod.Get.Method;
                        options.RelativePath = path;
                    },
                    cancellationToken: cancellationToken
                );
            if (!response.IsSuccessStatusCode)
            {
                using (response)
                {
                    if (IsDevice)
                        throw new DashboardDependencyException(
                            "Pointilla could not provide dashboard maps. Check application access and availability."
                        );
                    response.EnsureSuccessStatusCode();
                }
            }
            return response;
        }

        private void ValidatePlant(string plantCode, IEnumerable<PointillaMapResponse> maps)
        {
            if (
                IsDevice
                && maps.Any(map =>
                    !string.Equals(map.PlantCode, plantCode, StringComparison.OrdinalIgnoreCase)
                )
            )
                throw new DashboardDependencyException(
                    "Pointilla returned a map outside the requested plant."
                );
        }
    }
}
