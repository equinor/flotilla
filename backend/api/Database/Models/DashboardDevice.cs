using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Api.Database.Models
{
    public class DashboardDevice
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        [MaxLength(100)]
        public required string Name { get; set; }

        [JsonIgnore]
        [MaxLength(64)]
        public required string CredentialHash { get; set; }

        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? RevokedAt { get; set; }
        public List<Installation> Installations { get; set; } = [];
    }
}
