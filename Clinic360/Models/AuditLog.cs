using System.ComponentModel.DataAnnotations;

namespace Clinic360.Models
{
    public class AuditLog
    {
        [Key]
        public int AuditLogId { get; set; }

        [MaxLength(450)]
        public string? UserId { get; set; }

        [Required]
        [MaxLength(100)]
        public string Action { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string EntityType { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string EntityId { get; set; } = string.Empty;

        public DateTimeOffset TimestampUtc { get; set; } = DateTimeOffset.UtcNow;

        [MaxLength(100)]
        public string? CorrelationId { get; set; }

        public string? MetadataJson { get; set; }
    }
}