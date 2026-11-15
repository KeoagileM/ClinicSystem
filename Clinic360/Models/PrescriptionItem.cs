using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Clinic360.Models
{
    public class PrescriptionItem
    {
        [Key]
        public int PrescriptionItemId { get; set; }

        [Required]
        public int PrescriptionId { get; set; }

        [Required]
        [MaxLength(100)]
        public string MedicationName { get; set; } = string.Empty;

        [MaxLength(50)]
        public string? Strength { get; set; }

        [Required]
        [MaxLength(250)]
        public string DosageInstructions { get; set; } = string.Empty;

        [MaxLength(50)]
        public string? Route { get; set; }

        [MaxLength(50)]
        public string? Frequency { get; set; }

        [MaxLength(50)]
        public string? Duration { get; set; }

        [Required]
        public int Quantity { get; set; }

        [ForeignKey("PrescriptionId")]
        public Prescription? Prescription { get; set; }
    }
}