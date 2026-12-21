using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
#pragma warning disable CS8618
namespace Api.Database.Models
{
    public class MissionRun : SortableRecord
    {
        public MissionRun() { }

        public MissionRun(MissionRun missionRun)
        {
            Id = Guid.NewGuid().ToString();
            RobotMissionId = missionRun.RobotMissionId;
            MissionId = missionRun.MissionId;
            InstallationCode = missionRun.InstallationCode;
            CreationTime = missionRun.CreationTime;
            Robot = missionRun.Robot;
            Tasks = [.. missionRun.Tasks.Select(t => new MissionTask(t))];
            Description = missionRun.Description;
            Comment = missionRun.Comment;
            InspectionArea = missionRun.InspectionArea;
            EstimatedTaskDuration = missionRun.EstimatedTaskDuration;
            Name = missionRun.Name;
        }

        private MissionStatus _status = MissionStatus.Queued;

        private IList<MissionTask> _tasks;

        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public string Id { get; set; }

        [Required]
        public string MissionId { get; set; }

        [MaxLength(200)]
        public string? RobotMissionId { get; set; }

        [Required]
        public MissionStatus Status
        {
            get => _status;
            set
            {
                _status = value;
                if (IsCompleted && EndTime is null)
                {
                    EndTime = DateTime.UtcNow;
                }
                // If a mission is resumed
                else if (!IsCompleted && EndTime is not null)
                {
                    EndTime = null;
                }

                if (_status is MissionStatus.Ongoing && StartTime is null)
                {
                    StartTime = DateTime.UtcNow;
                }
            }
        }

        [Required]
        [MaxLength(200)]
        public string InstallationCode { get; set; }

        [Required]
        public DateTime CreationTime { get; set; }

        [Required]
        public virtual Robot Robot { get; set; }

        // The tasks are always returned ordered by their order field
        [Required]
        public IList<MissionTask> Tasks
        {
            get => _tasks != null ? _tasks.OrderBy(t => t.TaskOrder).ToList() : [];
            set => _tasks = value;
        }

        [MaxLength(450)]
        public string? Description { get; set; }

        [MaxLength(450)]
        public string? StatusReason { get; set; }

        [MaxLength(1000)]
        public string? Comment { get; set; }

        [Required]
        public InspectionArea InspectionArea { get; set; }

        public bool IsCompleted =>
            _status
                is MissionStatus.Aborted
                    or MissionStatus.Cancelled
                    or MissionStatus.Successful
                    or MissionStatus.PartiallySuccessful
                    or MissionStatus.Failed;

        public DateTime? StartTime { get; private set; }

        public DateTime? EndTime { get; private set; }

        /// <summary>
        ///     The estimated duration of each task in the mission in seconds
        /// </summary>
        public uint? EstimatedTaskDuration { get; set; }

        [Required]
        [MaxLength(200)]
        public string Name { get; set; }

        public bool IsDeprecated { get; set; }

        public MissionTask? GetTaskById(string taskId)
        {
            return Tasks.FirstOrDefault(task => task.Id.Equals(taskId, StringComparison.Ordinal));
        }

        public static MissionStatus GetMissionStatusFromString(string status)
        {
            return status switch
            {
                "successful" => MissionStatus.Successful,
                "not_started" => MissionStatus.Pending,
                "in_progress" => MissionStatus.Ongoing,
                "failed" => MissionStatus.Failed,
                "cancelled" => MissionStatus.Cancelled,
                "paused" => MissionStatus.Paused,
                _ => throw new ArgumentException(
                    $"Failed to parse mission status '{status}' as it's not supported"
                ),
            };
        }

        public bool IncludesUnsupportedInspectionType()
        {
            if (this.RobotMissionId is not null)
                return this.Robot.RobotCapabilities?.Contains(RobotCapabilitiesEnum.stored_mission)
                    != true;

            if (this.Robot.RobotCapabilities == null)
                return false;

            return this.Tasks.Any(task =>
                !task.IsSupportedSensorType(this.Robot.RobotCapabilities)
            );
        }

        public void SetEstimatedTaskDuration()
        {
            if (Robot.AverageDurationPerTag is not null)
            {
                EstimatedTaskDuration = (uint)Robot.AverageDurationPerTag;
            }
        }
    }

    public enum MissionStatus
    {
        Pending,
        Ongoing,
        Paused,
        Aborted,
        Cancelled,
        Failed,
        Successful,
        PartiallySuccessful,
        Queued,
    }
}
