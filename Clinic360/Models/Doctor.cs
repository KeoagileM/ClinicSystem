using System.ComponentModel.DataAnnotations;

namespace Clinic360.Models
{
    public class Doctor
    {
        [Key]
        public int DoctorId { get; set; }

        // Unique link to AspNetUsers
        [Required]
        [MaxLength(450)]
        public string UserId { get; set; } = string.Empty;

        [Required]
        [MaxLength(50)]
        public string ProfessionalRegistrationNumber { get; set; } = string.Empty;

        [MaxLength(100)]
        public string Specialization { get; set; } = string.Empty;

        public bool IsActive { get; set; } = true;
    }
}