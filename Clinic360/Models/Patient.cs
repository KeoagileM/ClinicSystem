using System.ComponentModel.DataAnnotations;

namespace Clinic360.Models
{
    public class Patient
    {
        [Key]
        public int PatientId { get; set; }

        // Links to AspNetUsers. Nullable to allow walk-ins.
        [MaxLength(450)]
        public string? UserId { get; set; }

        [Required]
        [MaxLength(20)]
        public string PatientNumber { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string FirstName { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string LastName { get; set; } = string.Empty;

        [Required]
        public DateTime DateOfBirth { get; set; }

        [MaxLength(20)]
        public string? PhoneNumber { get; set; }

        [MaxLength(200)]
        public string? Address { get; set; }
    }
}