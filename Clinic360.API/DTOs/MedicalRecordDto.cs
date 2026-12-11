namespace Clinic360.API.DTOs
{
    public class MedicalRecordDto
    {
        public int ConsultationId { get; set; }
        public DateTimeOffset Date { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string Diagnosis { get; set; } = string.Empty;
        public List<PrescriptionItemDto> Prescriptions { get; set; } = new();

        // New (extra fields are ignored by the old app)
        public int AppointmentId { get; set; }
        public int DoctorId { get; set; }
        public string Specialization { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
    }

    public class PrescriptionItemDto
    {
        public string MedicationName { get; set; } = string.Empty;
        public string? DosageInstructions { get; set; }
        public int Quantity { get; set; }

        // New
        public string? Form { get; set; }
        public string? NappiCode { get; set; }
        public DateTimeOffset PrescribedAt { get; set; }
    }

    public class MedicalRecordSummaryDto
    {
        public int TotalConsultations { get; set; }
        public int TotalPrescribedItems { get; set; }
        public DateTimeOffset? LastVisit { get; set; }
        public string? LastDoctorName { get; set; }
        public string? LastDiagnosis { get; set; }
        public string Allergies { get; set; } = "None";
    }

    /// <summary>One prescribed medicine with the visit it came from (for the Meds screen).</summary>
    public class PrescribedMedicationDto
    {
        public int ConsultationId { get; set; }
        public DateTimeOffset PrescribedAt { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string Diagnosis { get; set; } = string.Empty;
        public string MedicationName { get; set; } = string.Empty;
        public string? DosageInstructions { get; set; }
        public int Quantity { get; set; }
        public string? Form { get; set; }
    }
}