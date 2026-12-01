using System.ComponentModel.DataAnnotations;

namespace Api.Controllers.Models
{
    public class DashboardInspectionQuery
    {
        [Required]
        [RegularExpression("^[A-Za-z0-9]{3}$")]
        public string InstallationCode { get; set; } = "";

        [Range(1, int.MaxValue)]
        public int PageNumber { get; set; } = 1;

        [Range(1, 200)]
        public int PageSize { get; set; } = 200;

        [MaxLength(200)]
        public string[] InspectionIds { get; set; } = [];

        [StringLength(200)]
        public string? Tag { get; set; }

        [MaxLength(20)]
        public string[] AnalysisTypes { get; set; } = [];

        public DateTimeOffset? MinCreationTime { get; set; }
        public DateTimeOffset? MaxCreationTime { get; set; }
    }
}
