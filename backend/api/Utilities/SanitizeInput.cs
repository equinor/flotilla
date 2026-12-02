using Api.Controllers.Models;
using Api.Database.Models;

namespace Api.Utilities
{
    public static class Sanitize
    {
        public static string SanitizeUserInput(string? inputString)
        {
            return inputString?.Replace("\n", "").Replace("\r", "") ?? string.Empty;
        }

        public static ScheduleMissionQuery SanitizeUserInput(ScheduleMissionQuery inputQuery)
        {
            inputQuery.RobotId = SanitizeUserInput(inputQuery.RobotId);
            return inputQuery;
        }

        public static CreateMissionQuery SanitizeUserInput(CreateMissionQuery inputQuery)
        {
            inputQuery.InstallationCode = SanitizeUserInput(inputQuery.InstallationCode);
            inputQuery.Name = SanitizeUserInput(inputQuery.Name);

            return inputQuery;
        }

        public static UpdateRobotQuery SanitizeUserInput(UpdateRobotQuery inputQuery)
        {
            inputQuery.InspectionAreaId =
                inputQuery.InspectionAreaId == null
                    ? null
                    : SanitizeUserInput(inputQuery.InspectionAreaId);
            inputQuery.MissionId =
                inputQuery.MissionId == null ? null : SanitizeUserInput(inputQuery.MissionId);

            return inputQuery;
        }

        public static FeedbackQuery SanitizeUserInput(FeedbackQuery inputQuery)
        {
            inputQuery.Title = SanitizeUserInput(inputQuery.Title);
            inputQuery.Email = SanitizeUserInput(inputQuery.Email);
            inputQuery.ShortName = SanitizeUserInput(inputQuery.ShortName);
            inputQuery.Url = SanitizeUserInput(inputQuery.Url);
            return inputQuery;
        }
    }
}
