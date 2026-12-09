using System;
using System.Collections.Generic;

namespace Clinic360.API.Models;

public partial class Medication
{
    public int MedicationId { get; set; }

    public string NappiCode { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string? Ingredients { get; set; }

    public int IngredientCount { get; set; }

    public string? FormCode { get; set; }

    public string? FormName { get; set; }

    public decimal? PackSize { get; set; }

    public string? Schedule { get; set; }

    public string? OriginatorOrGeneric { get; set; }

    public string? AtcCode { get; set; }

    public decimal? Sep { get; set; }

    public decimal? UnitPrice { get; set; }

    public long? SalesVolume { get; set; }

    public bool IsActive { get; set; }

    public string? StatusNote { get; set; }
}
