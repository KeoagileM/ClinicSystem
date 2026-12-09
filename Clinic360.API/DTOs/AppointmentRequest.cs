using System.ComponentModel.DataAnnotations;

namespace Clinic360.API.DTOs
{
    public class AppointmentRequest
    {
        [Range(1, int.MaxValue)]
        public int DoctorId { get; set; }

        public DateTime StartTime { get; set; }

        [Required]
        [StringLength(250)]
        public string Reason { get; set; } = "";
    }
}