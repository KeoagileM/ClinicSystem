using System;
using System.Collections.Generic;

namespace Clinic360.API.Models;

public partial class Prescription
{
    public int PrescriptionId { get; set; }

    public int ConsultationId { get; set; }

    public int DoctorId { get; set; }

    public DateTimeOffset PrescribedAt { get; set; }

    public virtual Consultation Consultation { get; set; } = null!;

    public virtual Doctor Doctor { get; set; } = null!;

    public virtual ICollection<PrescriptionItem> PrescriptionItems { get; set; } = new List<PrescriptionItem>();
}
