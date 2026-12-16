using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Api.Database.Models;
using Api.Services;
using Api.Services.Models;

namespace Api.Test.Mocks
{
    public class MockIsarService : IIsarService
    {
        public bool isScheduleCalled = false;

        public async Task ScheduleMission(Robot robot, MissionRun mission)
        {
            isScheduleCalled = true;

            await Task.Run(() => Thread.Sleep(1));
        }

        public async Task UnscheduleMission(Robot robot, string missionId)
        {
            await Task.Run(() => Thread.Sleep(1));
        }

        public async Task ReturnHome(Robot robot)
        {
            await Task.Run(() => Thread.Sleep(1));
        }

        public async Task StopMission(Robot robot)
        {
            await Task.Run(() => Thread.Sleep(1));
        }

        public async Task PauseMission(Robot robot)
        {
            await Task.Run(() => Thread.Sleep(1));
        }

        public async Task ResumeMission(Robot robot)
        {
            await Task.Run(() => Thread.Sleep(1));
        }

        public async Task<MediaConfig?> GetMediaStreamConfig(Robot robot)
        {
            await Task.Run(() => Thread.Sleep(1));
            return new MediaConfig
            {
                Url = "mockURL",
                Token = "mockToken",
                RobotId = robot.Id,
                MediaConnectionType = MediaConnectionType.LiveKit,
            };
        }

        public async Task ReleaseInterventionNeeded(string robotIsarUri)
        {
            await Task.Run(() => Thread.Sleep(1));
        }

        public async Task SendToLockdown(string robotIsarUri)
        {
            await Task.Run(() => Thread.Sleep(1));
        }

        public async Task ReleaseFromLockdown(string robotIsarUri)
        {
            await Task.Run(() => Thread.Sleep(1));
        }

        public async Task SetMaintenanceMode(string robotIsarUri)
        {
            await Task.Run(() => Thread.Sleep(1));
        }

        public async Task ReleaseMaintenanceMode(string robotIsarUri)
        {
            await Task.Run(() => Thread.Sleep(1));
        }

        public async Task UpdateExclusionPolygons(string robotIsarUri, List<AreaPolygon> polygons)
        {
            await Task.Run(() => Thread.Sleep(1));
        }
    }
}
