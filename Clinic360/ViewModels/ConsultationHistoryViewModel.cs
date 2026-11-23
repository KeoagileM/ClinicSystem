using System;

namespace Clinic360.ViewModels
{
    public class ConsultationHistoryViewModel
    {
        public int ConsultationId { get; set; }
        public DateTimeOffset Date { get; set; }
        public string Diagnosis { get; set; } = string.Empty;
        public string? MedicationName { get; set; }
        public string? DosageInstructions { get; set; }
        public int Quantity { get; set; }
        public string DoctorName { get; set; } = string.Empty;
    }
}