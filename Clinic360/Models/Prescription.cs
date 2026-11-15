using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Clinic360.Models
{
    public class Prescription
    {
        [Key]
        public int PrescriptionId { get; set; }

        [Required]
        public int ConsultationId { get; set; }

        [Required]
        public int PrescribedByDoctorId { get; set; }

        public DateTimeOffset PrescribedAt { get; set; } = DateTimeOffset.UtcNow;

        [MaxLength(500)]
        public string? Instructions { get; set; }

        // Navigation properties
        [ForeignKey("ConsultationId")]
        public Consultation? Consultation { get; set; }

        [ForeignKey("PrescribedByDoctorId")]
        public Doctor? Doctor { get; set; }

        public ICollection<PrescriptionItem> Items { get; set; } = new List<PrescriptionItem>();
    }
}