using System.ComponentModel.DataAnnotations;

namespace Clinic360.API.DTOs
{
    public class CreateAppointmentRequest
    {
        [Required]
        public int DoctorId { get; set; }

        [Required]
        public DateTime StartTime { get; set; }

        [MaxLength(250)]
        public string Reason { get; set; } = string.Empty;
    }
}