namespace Clinic360.API.DTOs
{
    public class AppointmentSlotDto
    {
        // Clinic wall-clock time with no offset (e.g. "2026-12-11T09:00:00"),
        // so the app can send the very same value back when booking.
        public DateTime StartTime { get; set; }
        public string Time { get; set; } = string.Empty;   // "09:00" for display
        public bool IsAvailable { get; set; }
    }
}