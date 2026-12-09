using System;
using System.Collections.Generic;

namespace Clinic360.API.Models;

public partial class PrescriptionItem
{
    public int PrescriptionItemId { get; set; }

    public int PrescriptionId { get; set; }

    public string MedicationName { get; set; } = null!;

    public string? DosageInstructions { get; set; }

    public int Quantity { get; set; }

    public string? NappiCode { get; set; }

    public virtual Prescription Prescription { get; set; } = null!;
}
