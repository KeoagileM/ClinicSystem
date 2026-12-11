namespace Clinic360.API.DTOs
{
    public class DashboardDto
    {
        public int PatientId { get; set; }
        public string PatientNumber { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Initials { get; set; } = string.Empty;
        public string Allergies { get; set; } = "None";

        public int UnreadNotifications { get; set; }
        public int UpcomingAppointments { get; set; }

        /// <summary>Null when the patient has nothing booked.</summary>
        public DashboardAppointmentDto? NextAppointment { get; set; }

        /// <summary>Null when the patient has never had a consultation.</summary>
        public DashboardLastVisitDto? LastVisit { get; set; }

        public List<DashboardMedicationDto> RecentMedications { get; set; } = new();
    }

    public class DashboardAppointmentDto
    {
        public int AppointmentId { get; set; }
        public int DoctorId { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string DoctorInitials { get; set; } = string.Empty;
        public string Specialization { get; set; } = string.Empty;
        public DateTimeOffset StartTime { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;

        /// <summary>0 = today, 1 = tomorrow, ...</summary>
        public int DaysUntil { get; set; }

        /// <summary>"Today", "Tomorrow" or "In 3 days" (for the teal badge).</summary>
        public string WhenLabel { get; set; } = string.Empty;

        public bool CanCancel { get; set; }
        public bool CanReschedule { get; set; }
    }

    public class DashboardLastVisitDto
    {
        public int ConsultationId { get; set; }
        public DateTimeOffset Date { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string Diagnosis { get; set; } = string.Empty;
    }

    public class DashboardMedicationDto
    {
        public string MedicationName { get; set; } = string.Empty;
        public string? DosageInstructions { get; set; }
        public int Quantity { get; set; }
        public DateTimeOffset PrescribedAt { get; set; }
        public string DoctorName { get; set; } = string.Empty;
    }
}