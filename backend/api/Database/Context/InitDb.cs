using Api.Database.Models;
using Microsoft.EntityFrameworkCore;

namespace Api.Database.Context
{
    public static class InitDb
    {
        private const string KaarstoInspectionArea = "K-Lab";
        private const string KaarstoInspectionAreaWithoutRobot = "Area Without Robot";
        private const string NorthernLightsInspectionArea = "Northern Lights Inspection Area";

        private static readonly (
            Position RobotPosition,
            Position TargetPosition
        )[] kaarstoTaskLocations =
        [
            (new(20184.373f, 5251.362f, 14.392f), new(20185.643f, 5251.3f, 14.716f)),
            (new(20183.297f, 5252.729f, 14.497f), new(20185.643f, 5253.9f, 16.08f)),
            (new(20182.22f, 5254.095f, 14.602f), new(20182.11f, 5255.75f, 15.7f)),
        ];

        private static readonly (
            Position RobotPosition,
            Position TargetPosition
        )[] kaarstoMappedAreaTaskLocations =
        [
            (new(20245.0f, 5098.0f, 10.3f), new(20247.0f, 5100.0f, 11.8f)),
            (new(20245.0f, 5086.0f, 10.3f), new(20247.5f, 5086.0f, 11.8f)),
            (new(20245.0f, 5074.0f, 10.3f), new(20247.5f, 5074.0f, 11.8f)),
            (new(20248.0f, 5062.0f, 10.3f), new(20250.0f, 5060.0f, 11.8f)),
            (new(20260.0f, 5062.0f, 10.3f), new(20260.0f, 5060.0f, 11.8f)),
            (new(20273.0f, 5064.0f, 10.3f), new(20273.0f, 5061.5f, 11.8f)),
            (new(20286.0f, 5066.0f, 10.3f), new(20288.0f, 5064.0f, 11.8f)),
            (new(20290.0f, 5078.0f, 10.3f), new(20292.5f, 5078.0f, 11.8f)),
            (new(20288.0f, 5092.0f, 10.3f), new(20290.0f, 5094.0f, 11.8f)),
            (new(20262.0f, 5092.0f, 10.3f), new(20262.0f, 5094.5f, 11.8f)),
        ];

        private static readonly (
            Position RobotPosition,
            Position TargetPosition
        )[] northernLightsTaskLocations =
        [
            (new(251.55f, 260.352f, 105.101f), new(251.58f, 257.187f, 106.2f)),
            (new(266.328f, 256.488f, 105.051f), new(264.541f, 256.555f, 105.789f)),
            (new(270.308f, 256.559f, 105.051f), new(268.542f, 256.56f, 105.77f)),
            (new(274.466f, 256.39f, 105.051f), new(272.542f, 256.56f, 105.796f)),
            (new(286.617f, 264.12f, 105.052f), new(287.925f, 262.502f, 106.228f)),
            (new(288.092f, 264.081f, 105.052f), new(289.421f, 262.538f, 106.188f)),
            (new(288.804f, 263.906f, 105.052f), new(291.123f, 263.494f, 105.551f)),
            (new(292.974f, 263.985f, 105.051f), new(294.735f, 263.513f, 105.539f)),
            (new(258.603f, 278.044f, 105.053f), new(258.603f, 278.044f, 105.053f)),
            (new(264.225f, 280.057f, 105.053f), new(264.225f, 280.057f, 105.053f)),
            (new(263.849f, 275.218f, 105.053f), new(263.849f, 275.218f, 105.053f)),
            (new(262.579f, 288.105f, 105.051f), new(262.579f, 288.105f, 105.051f)),
            (new(264.229f, 284.292f, 105.055f), new(264.229f, 284.292f, 105.055f)),
            (new(280.556f, 287.122f, 105.051f), new(280.556f, 287.122f, 105.051f)),
            (new(270.526f, 289.155f, 105.059f), new(270.526f, 289.155f, 105.059f)),
            (new(270.176f, 284.116f, 105.057f), new(270.176f, 284.116f, 105.057f)),
        ];

        // Single-inspection missions avoid grouped SARA analyses.
        private sealed record MissionScenario(
            string MissionName,
            string TagId,
            string Description,
            SensorType SensorType,
            AnalysisType[] AnalysisTypes,
            string Comment,
            float? VideoDuration = null,
            Func<AcousticInspectionMetadata>? AcousticInspectionMetadata = null
        );

        private static readonly MissionScenario[] scenarios =
        [
            new MissionScenario(
                "CLOE - Empty glass",
                "cloe-empty",
                "Constant level oiler with an empty sight glass",
                SensorType.Image,
                [AnalysisType.CLOE],
                "Oil level should read at or near 0 %, which is below the alert bound and should raise an alert in SARA."
            ),
            new MissionScenario(
                "CLOE - Low level",
                "cloe-low",
                "Constant level oiler with a low oil level",
                SensorType.Image,
                [AnalysisType.CLOE],
                "Oil level should land between the warning and alert bounds and should raise a warning in SARA."
            ),
            new MissionScenario(
                "CLOE - Normal level",
                "cloe-normal",
                "Constant level oiler with a normal oil level",
                SensorType.Image,
                [AnalysisType.CLOE],
                "Oil level should read above the warning bound and should not raise anything in SARA."
            ),
            new MissionScenario(
                "CLOE - Rain drops on lens",
                "cloe-rain-drops",
                "Constant level oiler seen through a lens covered in rain drops",
                SensorType.Image,
                [AnalysisType.CLOE],
                "Verifies that CLOE behaves sensibly when the image is degraded rather than simply absent."
            ),
            new MissionScenario(
                "Fencilla - Intact fence",
                "fence-intact",
                "Fence in good condition",
                SensorType.Image,
                [AnalysisType.Fencilla],
                "Fencilla should report no break, so nothing should be raised in SARA."
            ),
            new MissionScenario(
                "Fencilla - Fence with hole",
                "fence-hole",
                "Fence with a hole in it",
                SensorType.Image,
                [AnalysisType.Fencilla],
                "Fencilla should report a break, which should raise an alert in SARA."
            ),
            new MissionScenario(
                "Fencilla - Rain drops on lens",
                "fence-rain-drops",
                "Fence seen through a lens covered in rain drops",
                SensorType.Image,
                [AnalysisType.Fencilla],
                "Verifies that Fencilla behaves sensibly when the image is degraded rather than simply absent."
            ),
            new MissionScenario(
                "Thermal reading - Normal temperature",
                "thermal-normal",
                "Thermal reading of equipment at a normal temperature",
                SensorType.ThermalImage,
                [AnalysisType.ThermalReading],
                "Verifies that a thermal reading is produced and stored. Requires a reference polygon seeded in SARA for this tag."
            ),
            new MissionScenario(
                "Thermal reading - Hot spot",
                "thermal-hot-spot",
                "Thermal reading of equipment with a hot spot",
                SensorType.ThermalImage,
                [AnalysisType.ThermalReading],
                "Verifies that an elevated thermal reading is produced. Note that SARA has no thermal bounds configured, so this cannot raise an alarm yet."
            ),
            new MissionScenario(
                "CO2 measurement",
                "co2-measurement",
                "CO2 measurement",
                SensorType.CO2Measurement,
                [AnalysisType.CO2],
                "Verifies that a CO2 measurement arrives and is stored as a time series. CO2 has no analyzer and cannot raise an alarm."
            ),
            new MissionScenario(
                "Image without analysis",
                "image-no-analysis",
                "Image taken without any analysis requested",
                SensorType.Image,
                [],
                "Verifies that an image is stored and displayed when no analysis is requested."
            ),
            new MissionScenario(
                "Failed task",
                "task-failure",
                "Image inspection that deliberately fails in isar-robot",
                SensorType.Image,
                [],
                "Expected to fail. The task-failure tag makes isar-robot fail the task rather than an analysis or upload."
            ),
            new MissionScenario(
                "Video inspection",
                "video",
                "Video recording",
                SensorType.Video,
                [],
                "Verifies that a video arrives and can be played back.",
                VideoDuration: 10f
            ),
            new MissionScenario(
                "Thermal video inspection",
                "thermal-video",
                "Thermal video recording",
                SensorType.ThermalVideo,
                [],
                "Verifies that a thermal video arrives and can be played back.",
                VideoDuration: 10f
            ),
            new MissionScenario(
                "Acoustic measurement",
                "acoustic",
                "Acoustic leak measurement",
                SensorType.AcousticMeasurement,
                [],
                "Verifies that an acoustic measurement and its metadata arrive.",
                AcousticInspectionMetadata: () =>
                    new AcousticInspectionMetadata(
                        frequencyFrom: 20_000f,
                        frequencyTo: 60_000f,
                        snrValueThreshold: 3f,
                        detectionType: AcousticDetectionType.Leak
                    )
            ),
            new MissionScenario(
                "Audio recording",
                "audio",
                "Audio recording",
                SensorType.Audio,
                [],
                "Verifies that an audio recording arrives and can be played back.",
                VideoDuration: 10f
            ),
            new MissionScenario(
                "Xam-8000 gas recording",
                "xam-gas",
                "Xam-8000 gas recording",
                SensorType.Xam8000GasMeasurement,
                [],
                "Verifies that a Xam-8000 gas measurement arrives and can be processed."
            ),
        ];

        private static readonly MissionScenario inspectionAreaGuardScenario = new(
            "Blocked - Mission in area without robot",
            "blocked-area",
            "Image in an inspection area that holds no robot",
            SensorType.Image,
            [],
            "Expected to be rejected. Verifies that a mission cannot be started in an inspection area the robot is not in."
        );

        private static Plant CreatePlant(
            string installationCode,
            string name,
            string plantCode,
            List<DataViewName> relevantDataViews
        )
        {
            return new Plant
            {
                Id = Guid.NewGuid().ToString(),
                Installation = new Installation
                {
                    Id = Guid.NewGuid().ToString(),
                    Name = name,
                    InstallationCode = installationCode,
                    RelevantDataViews = relevantDataViews,
                },
                Name = name,
                PlantCode = plantCode,
            };
        }

        private static InspectionArea CreateInspectionArea(Plant plant, string name)
        {
            return new InspectionArea
            {
                Id = Guid.NewGuid().ToString(),
                Plant = plant,
                Installation = plant.Installation,
                Name = name,
            };
        }

        private static List<MissionDefinition> GetMissionDefinitions(
            List<InspectionArea> inspectionAreas
        )
        {
            var areasWithRobot = inspectionAreas.Where(area =>
                area.Name != KaarstoInspectionAreaWithoutRobot
            );

            var definitions = areasWithRobot
                .SelectMany(area => scenarios.Select(scenario => CreateMission(scenario, area)))
                .ToList();

            definitions.AddRange(areasWithRobot.Select(CreatePartiallySuccessfulMission));
            definitions.AddRange(areasWithRobot.Select(CreateAllTasksFailedMission));
            definitions.Add(
                CreateMission(
                    inspectionAreaGuardScenario,
                    inspectionAreas.Single(area => area.Name == KaarstoInspectionAreaWithoutRobot)
                )
            );
            definitions.AddRange(areasWithRobot.Select(CreateMixedInspectionMission));

            for (int missionIndex = 0; missionIndex < definitions.Count; missionIndex++)
            {
                var mission = definitions[missionIndex];
                var locations =
                    mission.InspectionArea.Name == NorthernLightsInspectionArea
                        ? northernLightsTaskLocations
                        : kaarstoTaskLocations;

                foreach (var (task, index) in mission.Tasks.Select((t, i) => (t, i)))
                {
                    var location = locations[(missionIndex + index - 1) % locations.Length];
                    task.RobotPose = new Pose { Position = new Position(location.RobotPosition) };
                    task.TargetPosition = new Position(location.TargetPosition);
                }
            }

            foreach (var area in areasWithRobot)
            {
                definitions.Add(CreateMultipleImagesWithoutAnalysisMission(area));
            }

            return definitions;
        }

        private static MissionDefinition CreateMultipleImagesWithoutAnalysisMission(
            InspectionArea inspectionArea
        )
        {
            var scenario = scenarios.Single(s => s.TagId == "image-no-analysis");
            var locations =
                inspectionArea.Name == NorthernLightsInspectionArea
                    ? northernLightsTaskLocations
                    : kaarstoMappedAreaTaskLocations;

            var tasks = Enumerable
                .Range(0, 10)
                .Select(index =>
                {
                    var task = CreateTask(scenario, index + 1);
                    var location = locations[index % locations.Length];
                    task.RobotPose = new Pose { Position = new Position(location.RobotPosition) };
                    task.TargetPosition = new Position(location.TargetPosition);
                    return task;
                })
                .ToList();

            return new MissionDefinition
            {
                Id = Guid.NewGuid().ToString(),
                Name = "Multiple images without analysis",
                InstallationCode = inspectionArea.Installation.InstallationCode,
                InspectionArea = inspectionArea,
                Comment =
                    "Ten image inspections without analysis spaced across the mapped plant area.",
                LastSuccessfulRun = null,
                Tasks = tasks,
            };
        }

        private static MissionDefinition CreateAllTasksFailedMission(InspectionArea inspectionArea)
        {
            var scenario = scenarios.Single(scenario => scenario.TagId == "task-failure");

            return new MissionDefinition
            {
                Id = Guid.NewGuid().ToString(),
                Name = "All tasks failed",
                InstallationCode = inspectionArea.Installation.InstallationCode,
                InspectionArea = inspectionArea,
                Comment =
                    "Expected to fail with isar-robot: both image inspection tasks fail. "
                    + "Verifies that a mission fails when none of its tasks succeed.",
                LastSuccessfulRun = null,
                Tasks = [CreateTask(scenario, 1), CreateTask(scenario, 2)],
            };
        }

        private static MissionDefinition CreatePartiallySuccessfulMission(
            InspectionArea inspectionArea
        )
        {
            string[] tags =
            [
                "image-no-analysis",
                "task-failure",
                "image-no-analysis",
                "task-failure",
            ];

            return new MissionDefinition
            {
                Id = Guid.NewGuid().ToString(),
                Name = "Partially successful mission",
                InstallationCode = inspectionArea.Installation.InstallationCode,
                InspectionArea = inspectionArea,
                Comment =
                    "Expected to be partially successful with isar-robot: tasks 1 and 3 succeed, "
                    + "and tasks 2 and 4 fail. Verifies that execution continues after a failed task.",
                LastSuccessfulRun = null,
                Tasks = tags.Select(
                        (tag, index) =>
                            CreateTask(
                                scenarios.Single(scenario => scenario.TagId == tag),
                                index + 1
                            )
                    )
                    .ToList(),
            };
        }

        private static MissionDefinition CreateMixedInspectionMission(InspectionArea inspectionArea)
        {
            string[] tags =
            [
                "image-no-analysis",
                "cloe-normal",
                "thermal-normal",
                "fence-intact",
                "cloe-low",
                "image-no-analysis",
                "fence-hole",
                "thermal-hot-spot",
                "cloe-empty",
                "video",
                "cloe-rain-drops",
                "fence-rain-drops",
                "co2-measurement",
                "thermal-normal",
                "fence-hole",
                "image-no-analysis",
            ];

            return new MissionDefinition
            {
                Id =
                    inspectionArea.Name == KaarstoInspectionArea
                        ? "97c0c59d-64ab-4f7b-b89e-51ae2b61b070"
                        : Guid.NewGuid().ToString(),
                Name = "Mixed inspections",
                InstallationCode = inspectionArea.Installation.InstallationCode,
                InspectionArea = inspectionArea,
                Comment =
                    "A varied inspection round combining oil level, fence, thermal, image, video and CO2 inspections, "
                    + "including repeated observations.",
                LastSuccessfulRun = null,
                Tasks = tags.Select(
                        (tag, index) =>
                            CreateTask(
                                scenarios.Single(scenario => scenario.TagId == tag),
                                index + 1
                            )
                    )
                    .ToList(),
            };
        }

        private static TaskDefinition CreateTask(MissionScenario scenario, int index)
        {
            return new TaskDefinition
            {
                Id = Guid.NewGuid().ToString(),
                TagId = scenario.TagId,
                Description = scenario.Description,
                RobotPose = new Pose(),
                TargetPosition = new Position(),
                SensorType = scenario.SensorType,
                AnalysisTypes = [.. scenario.AnalysisTypes],
                VideoDuration = scenario.VideoDuration,
                AcousticInspectionMetadata = scenario.AcousticInspectionMetadata?.Invoke(),
            };
        }

        private static MissionDefinition CreateMission(
            MissionScenario scenario,
            InspectionArea inspectionArea
        )
        {
            return new MissionDefinition
            {
                Id = Guid.NewGuid().ToString(),
                Name = scenario.MissionName,
                InstallationCode = inspectionArea.Installation.InstallationCode,
                InspectionArea = inspectionArea,
                Comment = scenario.Comment,
                LastSuccessfulRun = null,
                Tasks = [CreateTask(scenario, 1)],
            };
        }

        public static void PopulateDb(FlotillaDbContext context)
        {
            if (context.Installations.Any())
            {
                AddMissingMissionDefinitions(context);
                return;
            }

            var kaarsto = CreatePlant(
                "KAA",
                "Kårstø",
                "KAA",
                new List<DataViewName> { DataViewName.THERMAL_READING }
            );
            var northernLights = CreatePlant(
                "NLS",
                "Northern Lights",
                "NLT",
                new List<DataViewName> { DataViewName.CLOE, DataViewName.FENCILLA }
            );
            var klab = CreateInspectionArea(kaarsto, KaarstoInspectionArea);
            List<InspectionArea> inspectionAreas =
            [
                klab,
                CreateInspectionArea(kaarsto, KaarstoInspectionAreaWithoutRobot),
                CreateInspectionArea(northernLights, NorthernLightsInspectionArea),
            ];

            context.AddRange(inspectionAreas);
            context.AddRange(GetMissionDefinitions(inspectionAreas));
            context.Robots.Add(
                new Robot
                {
                    Id = Guid.NewGuid().ToString(),
                    IsarId = "00000000-0000-0000-0000-000000000000",
                    Name = "Placebot",
                    SerialNumber = "0001",
                    CurrentInstallation = kaarsto.Installation,
                    CurrentInspectionAreaId = klab.Id,
                    Status = RobotStatus.Offline,
                    Host = "localhost",
                    Port = 3000,
                    RobotCapabilities = [],
                }
            );

            context.SaveChanges();
            context.ChangeTracker.Clear();
        }

        private static void AddMissingMissionDefinitions(FlotillaDbContext context)
        {
            var inspectionAreas = context
                .InspectionAreas.Include(area => area.Installation)
                .Include(area => area.Plant)
                .ToList();

            if (!HasSeededInspectionAreas(inspectionAreas))
            {
                return;
            }

            var existingKeys = context
                .MissionDefinitions.Select(definition => new
                {
                    definition.InstallationCode,
                    InspectionAreaId = definition.InspectionArea.Id,
                    definition.Name,
                })
                .AsEnumerable()
                .Select(entry => (entry.InstallationCode, entry.InspectionAreaId, entry.Name))
                .ToHashSet();

            var missing = GetMissionDefinitions(inspectionAreas)
                .Where(definition =>
                    !existingKeys.Contains(
                        (definition.InstallationCode, definition.InspectionArea.Id, definition.Name)
                    )
                )
                .ToList();

            if (missing.Count == 0)
            {
                return;
            }

            context.MissionDefinitions.AddRange(missing);
            context.SaveChanges();
            context.ChangeTracker.Clear();
        }

        private static bool HasSeededInspectionAreas(List<InspectionArea> inspectionAreas)
        {
            var names = inspectionAreas.Select(area => area.Name).ToHashSet();
            return names.Contains(KaarstoInspectionArea)
                && names.Contains(KaarstoInspectionAreaWithoutRobot)
                && names.Contains(NorthernLightsInspectionArea);
        }
    }
}
