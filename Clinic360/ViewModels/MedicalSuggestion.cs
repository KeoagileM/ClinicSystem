namespace Clinic360.ViewModels
{
    /// <summary>One autocomplete result. Serialised to camelCase JSON for the prescription form.</summary>
    public class MedicationSuggestion
    {
        public string Nappi { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Ingredients { get; set; }
        public string? Form { get; set; }
        public decimal? PackSize { get; set; }
        public string? Schedule { get; set; }
        public string? Type { get; set; }      // Originator / Generic
        public decimal? Price { get; set; }    // Single Exit Price incl. VAT
    }
}