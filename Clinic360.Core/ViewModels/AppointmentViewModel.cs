using System;

namespace Clinic360.ViewModels
{
    public class AppointmentViewModel
    {
        public int AppointmentId { get; set; }
        public int PatientId { get; set; }
        public int DoctorId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string PatientNumber { get; set; } = string.Empty;
        public string DoctorName { get; set; } = string.Empty;

        public DateTimeOffset StartTime { get; set; }
        public DateTimeOffset? CheckedInAt { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Reason { get; set; } = "General Consultation";
        public string AvatarInitials { get; set; } = string.Empty;
        public string AvatarColorClass { get; set; } = string.Empty;
        public string ColorHex { get; set; } = string.Empty;

        public bool IsToday => StartTime.Date == Clinic360.Services.DatabaseService.ClinicToday;
        public bool CanCheckIn => IsToday && (Status == "Confirmed" || Status == "Requested");
        public bool CanReschedule => Status is "Requested" or "Confirmed" or "CheckedIn" or "NoShow";
        public bool CanCancel => Status is "Requested" or "Confirmed" or "CheckedIn";
        public bool CanMarkNoShow => (Status is "Requested" or "Confirmed") && StartTime <= DateTimeOffset.Now;
        public bool CanUndoCheckIn => Status == "CheckedIn";

        public int? WaitingMinutes => Status == "CheckedIn" && CheckedInAt.HasValue
            ? Math.Max(0, (int)(DateTimeOffset.Now - CheckedInAt.Value).TotalMinutes)
            : null;
    }
}
