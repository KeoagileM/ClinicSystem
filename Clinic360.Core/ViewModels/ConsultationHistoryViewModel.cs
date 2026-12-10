using System;
using System.Collections.Generic;
using System.Linq;

namespace Clinic360.ViewModels
{
    public class PrescriptionItemViewModel
    {
        public string MedicationName { get; set; } = string.Empty;
        public string? DosageInstructions { get; set; }
        public int Quantity { get; set; }
    }

    public class ConsultationHistoryViewModel
    {
        public int ConsultationId { get; set; }
        public DateTimeOffset Date { get; set; }
        public string Diagnosis { get; set; } = string.Empty;
        public string DoctorName { get; set; } = string.Empty;

        /// <summary>Every medication prescribed in this consultation.</summary>
        public List<PrescriptionItemViewModel> Items { get; set; } = new();

        // Backwards-compatible read-only shortcuts (first item) for any view that still uses them.
        public string? MedicationName => Items.FirstOrDefault()?.MedicationName;
        public string? DosageInstructions => Items.FirstOrDefault()?.DosageInstructions;
        public int Quantity => Items.FirstOrDefault()?.Quantity ?? 0;
    }
}