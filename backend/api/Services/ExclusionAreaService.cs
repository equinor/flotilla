using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Api.Controllers.Models;
using Api.Database.Context;
using Api.Database.Models;
using Api.Utilities;
using Microsoft.EntityFrameworkCore;

namespace Api.Services
{
    public interface IExclusionAreaService
    {
        public Task<IEnumerable<ExclusionArea>> ReadAll(bool readOnly = true);

        public Task<ExclusionArea?> ReadById(string id, bool readOnly = true);

        public Task<IEnumerable<ExclusionArea>> ReadByInstallationCode(
            string installationCode,
            bool readOnly = true
        );

        public Task<ExclusionArea?> ReadByInstallationAndPlantAndName(
            Installation installation,
            Plant plant,
            string exclusionAreaName,
            bool readOnly = true
        );

        public Task<List<MissionTask>> FilterOutExcludedMissionTasks(
            IList<MissionTask> missionTasks,
            string installationCode
        );

        public Task UpdateExclusionPolygonsOnRobots(Installation installation);

        public Task<ExclusionArea> Create(CreateExclusionAreaQuery newExclusionArea);

        public Task<ExclusionArea> Update(ExclusionArea exclusionArea);

        public Task<ExclusionArea?> Delete(string id);

        public void DetachTracking(FlotillaDbContext context, ExclusionArea exclusionArea);
    }

    [SuppressMessage(
        "Globalization",
        "CA1309:Use ordinal StringComparison",
        Justification = "EF Core refrains from translating string comparison overloads to SQL"
    )]
    [SuppressMessage(
        "Globalization",
        "CA1304:Specify CultureInfo",
        Justification = "Entity framework does not support translating culture info to SQL calls"
    )]
    public class ExclusionAreaService(
        FlotillaDbContext context,
        IInstallationService installationService,
        IPlantService plantService,
        IAccessRoleService accessRoleService,
        ISignalRService signalRService,
        IAreaPolygonService areaPolygonService,
        IRobotService robotService,
        IInspectionAreaService inspectionAreaService,
        IIsarService isarService,
        ILogger<ExclusionAreaService> logger
    ) : IExclusionAreaService
    {
        public async Task<IEnumerable<ExclusionArea>> ReadAll(bool readOnly = true)
        {
            var query = await GetExclusionAreas(readOnly: readOnly);
            return await query.ToListAsync();
        }

        public async Task<ExclusionArea?> ReadById(string id, bool readOnly = true)
        {
            var query = await GetExclusionAreas(readOnly: readOnly);
            return await query.FirstOrDefaultAsync(a => a.Id.Equals(id));
        }

        public async Task<IEnumerable<ExclusionArea>> ReadByInstallationCode(
            string installationCode,
            bool readOnly = true
        )
        {
            var installation = await installationService.ReadByInstallationCode(
                installationCode,
                readOnly: true
            );
            if (installation == null)
            {
                return [];
            }
            var query = await GetExclusionAreas(readOnly: readOnly);
            return await query
                .Where(a => a.Installation != null && a.Installation.Id.Equals(installation.Id))
                .ToListAsync();
        }

        public async Task<ExclusionArea?> ReadByInstallationAndPlantAndName(
            Installation installation,
            Plant plant,
            string name,
            bool readOnly = true
        )
        {
            var query = await GetExclusionAreas(readOnly: readOnly);
            return await query
                .Where(a =>
                    a.Name != null
                    && a.Plant != null
                    && a.Plant.Id.Equals(plant.Id)
                    && a.Installation != null
                    && a.Installation.Id.Equals(installation.Id)
                    && a.Name.ToLower().Equals(name.ToLower())
                )
                .Include(d => d.Plant)
                .Include(i => i.Installation)
                .FirstOrDefaultAsync();
        }

        public async Task<List<MissionTask>> FilterOutExcludedMissionTasks(
            IList<MissionTask> missionTasks,
            string installationCode
        )
        {
            var exclusionAreas = await ReadByInstallationCode(installationCode);

            return
            [
                .. missionTasks.Where(t =>
                    !exclusionAreas.Any(e =>
                        areaPolygonService.IsPositionInsidePolygon(
                            e.AreaPolygon.Positions,
                            t.RobotPose.Position,
                            e.AreaPolygon.ZMin,
                            e.AreaPolygon.ZMax
                        )
                    )
                ),
            ];
        }

        public async Task<ExclusionArea> Create(CreateExclusionAreaQuery newExclusionAreaQuery)
        {
            var installation = await installationService.ReadByInstallationCode(
                newExclusionAreaQuery.InstallationCode,
                readOnly: true
            )
                ?? throw new InstallationNotFoundException(
                    $"No installation with name {newExclusionAreaQuery.InstallationCode} could be found"
                );
            var plant = await plantService.ReadByInstallationAndPlantCode(
                installation,
                newExclusionAreaQuery.PlantCode,
                readOnly: true
            )
                ?? throw new PlantNotFoundException(
                    $"No plant with name {newExclusionAreaQuery.PlantCode} could be found"
                );

            if (newExclusionAreaQuery.Name != null)
            {
                var existingExclusionArea = await ReadByInstallationAndPlantAndName(
                    installation,
                    plant,
                    newExclusionAreaQuery.Name,
                    readOnly: true
                );

                if (existingExclusionArea != null)
                {
                    throw new ExclusionAreaExistsException(
                        $"Exclusion are with name {newExclusionAreaQuery.Name} already exists"
                    );
                }
            }

            var exclusionArea = new ExclusionArea
            {
                Name = newExclusionAreaQuery.Name,
                Installation = installation,
                Plant = plant,
                AreaPolygon = newExclusionAreaQuery.AreaPolygon,
            };

            context.Entry(exclusionArea.Installation).State = EntityState.Unchanged;
            context.Entry(exclusionArea.Plant).State = EntityState.Unchanged;

            await context.ExclusionAreas.AddAsync(exclusionArea);
            await ApplyDatabaseUpdate(exclusionArea.Installation);
            _ = signalRService.SendMessageAsync(
                "ExclusionArea created",
                exclusionArea.Installation,
                new ExclusionAreaResponse(exclusionArea)
            );
            DetachTracking(context, exclusionArea);
            return exclusionArea!;
        }

        public async Task<ExclusionArea> Update(ExclusionArea exclusionArea)
        {
            if (exclusionArea.Installation is not null)
            {
                context.Entry(exclusionArea.Installation).State = EntityState.Unchanged;
            }
            if (exclusionArea.Plant is not null)
            {
                context.Entry(exclusionArea.Plant).State = EntityState.Unchanged;
            }
            var entry = context.Update(exclusionArea);
            await ApplyDatabaseUpdate(exclusionArea.Installation);
            _ = signalRService.SendMessageAsync(
                "ExclusionArea updated",
                exclusionArea.Installation,
                new ExclusionAreaResponse(exclusionArea)
            );
            DetachTracking(context, exclusionArea);
            return entry.Entity;
        }

        public async Task UpdateExclusionPolygonsOnRobots(Installation installation)
        {
            var exclusionAreas = await ReadByInstallationCode(
                installation.InstallationCode,
                readOnly: true
            );
            var exclusionPolygons = exclusionAreas.Select(e => e.AreaPolygon).ToList();

            var robots = await robotService.ReadRobotsForInstallation(
                installation.InstallationCode,
                readOnly: true
            );
            var inspectionAreas = (
                await inspectionAreaService.ReadByInstallation(
                    installation.InstallationCode,
                    readOnly: true
                )
            ).ToDictionary(ia => ia.Id);

            foreach (var robot in robots)
            {
                if (
                    robot.RobotCapabilities?.Contains(RobotCapabilitiesEnum.exclusion_polygons)
                        != true
                    || robot.CurrentInspectionAreaId is null
                    || !inspectionAreas.TryGetValue(
                        robot.CurrentInspectionAreaId,
                        out var inspectionArea
                    )
                )
                {
                    continue;
                }

                var overlappingPolygons = inspectionArea.AreaPolygon is null
                    ? exclusionPolygons
                    :
                    [
                        .. exclusionPolygons.Where(exclusionPolygon =>
                            areaPolygonService.DoPolygonsOverlap(
                                exclusionPolygon,
                                inspectionArea.AreaPolygon
                            )
                        ),
                    ];

                try
                {
                    await isarService.UpdateExclusionPolygons(robot.IsarUri, overlappingPolygons);
                }
                catch (IsarCommunicationException e)
                {
                    logger.LogError(
                        e,
                        "Failed to update exclusion polygons on robot '{RobotId}' at '{IsarUri}'",
                        robot.Id,
                        robot.IsarUri
                    );
                }
            }
        }

        public async Task<ExclusionArea?> Delete(string id)
        {
            var query = await GetExclusionAreas(readOnly: false);
            var exclusionArea = await query.FirstOrDefaultAsync(ev => ev.Id.Equals(id));
            if (exclusionArea is null)
            {
                return null;
            }

            context.ExclusionAreas.Remove(exclusionArea);
            await ApplyDatabaseUpdate(exclusionArea.Installation);
            _ = signalRService.SendMessageAsync(
                "ExclusionArea deleted",
                exclusionArea.Installation,
                new ExclusionAreaResponse(exclusionArea)
            );

            return exclusionArea;
        }

        private async Task<IQueryable<ExclusionArea>> GetExclusionAreas(bool readOnly = true)
        {
            var accessibleInstallationCodes = await accessRoleService.GetAllowedInstallationCodes(
                AccessMode.Read
            );
            var query = context
                .ExclusionAreas.Include(p => p.Plant)
                    .ThenInclude(p => p.Installation)
                .Include(i => i.Installation)
                .Where(d =>
                    accessibleInstallationCodes.Contains(d.Installation.InstallationCode.ToUpper())
                );
            return readOnly ? query.AsNoTracking() : query.AsTracking();
        }

        private async Task ApplyDatabaseUpdate(Installation? installation)
        {
            var accessibleInstallationCodes = await accessRoleService.GetAllowedInstallationCodes(
                AccessMode.Write
            );
            if (
                installation == null
                || accessibleInstallationCodes.Contains(
                    installation.InstallationCode.ToUpper(CultureInfo.CurrentCulture)
                )
            )
                await context.SaveChangesAsync();
            else
                throw new UnauthorizedAccessException(
                    $"User does not have permission to update exclusion area in installation {installation.Name}"
                );
        }

        public void DetachTracking(FlotillaDbContext context, ExclusionArea exclusionArea)
        {
            if (
                exclusionArea.Installation != null
                && context.Entry(exclusionArea.Installation).State != EntityState.Detached
            )
                installationService.DetachTracking(context, exclusionArea.Installation);
            if (
                exclusionArea.Plant != null
                && context.Entry(exclusionArea.Plant).State != EntityState.Detached
            )
                plantService.DetachTracking(context, exclusionArea.Plant);
            context.Entry(exclusionArea).State = EntityState.Detached;
        }
    }
}
