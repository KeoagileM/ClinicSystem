using System.ComponentModel.DataAnnotations;

namespace Clinic360.API.DTOs
{
    public class RescheduleAppointmentRequest
    {
        [Required]
        public DateTime StartTime { get; set; }
    }
}