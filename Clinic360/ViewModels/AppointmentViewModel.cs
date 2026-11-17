namespace Clinic360.ViewModels
{
    public class AppointmentViewModel
    {
        public int AppointmentId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string PatientNumber { get; set; } = string.Empty;
        public string DoctorName { get; set; } = string.Empty;

        public DateTimeOffset StartTime { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Reason { get; set; } = "General Consultation"; // Default for now
        public string AvatarInitials { get; set; } = string.Empty;
        public string AvatarColorClass { get; set; } = string.Empty;
        public string ColorHex { get; set; } = string.Empty;
    }
}