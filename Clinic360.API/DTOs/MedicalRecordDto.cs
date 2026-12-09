namespace Clinic360.API.DTOs
{
    public class MedicalRecordDto
    {
        public int ConsultationId { get; set; }
        public DateTimeOffset Date { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string Diagnosis { get; set; } = string.Empty;
        public List<PrescriptionItemDto> Prescriptions { get; set; } = new();
    }

    public class PrescriptionItemDto
    {
        public string MedicationName { get; set; } = string.Empty;
        public string? DosageInstructions { get; set; }
        public int Quantity { get; set; }
    }
}