namespace Clinic360.API.DTOs
{
    public class AppointmentDto
    {
        public int AppointmentId { get; set; }
        public int DoctorId { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string Specialization { get; set; } = string.Empty;
        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset EndTime { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;

        // Tells the app whether to show the Cancel / Reschedule buttons
        public bool CanCancel { get; set; }
        public bool CanReschedule { get; set; }
    }
}