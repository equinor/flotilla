using System.ComponentModel.DataAnnotations;

namespace Api.Controllers.Models
{
    public class CreateDashboardDeviceQuery
    {
        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = "";

        [Required]
        [MinLength(1)]
        public string[] InstallationCodes { get; set; } = [];

        public DateTimeOffset ExpiresAt { get; set; }
    }

    public record DashboardDeviceResponse(
        Guid Id,
        string Name,
        string[] InstallationCodes,
        DateTimeOffset CreatedAt,
        DateTimeOffset ExpiresAt,
        DateTimeOffset? RevokedAt
    );

    public record IssuedDashboardDeviceResponse(DashboardDeviceResponse Device, string Credential);
}
