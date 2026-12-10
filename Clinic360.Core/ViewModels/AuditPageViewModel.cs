using Microsoft.AspNetCore.Mvc.Rendering;

namespace Clinic360.ViewModels
{
    public class AuditFilter
    {
        public string? Search { get; set; }
        public string? Actor { get; set; }
        public string? ActionName { get; set; }   // not "Action": that name is used by MVC routing
        public string? EntityType { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
    }

    public class AuditEntryViewModel
    {
        public string UserName { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string EntityType { get; set; } = string.Empty;
        public string EntityId { get; set; } = string.Empty;
        public string Details { get; set; } = string.Empty;
        public DateTimeOffset Timestamp { get; set; }

        public string BadgeClass =>
            Has("Failed") || Has("Deactivated") || Has("Cancelled") ? "danger" :
            Has("No Show") || Has("NoShow") || Has("Rescheduled") ? "warning" :
            Has("Done") || Has("Created") || Has("Registered") || Has("Activated") ? "success" :
            Has("Sign") ? "neutral" : "info";

        private bool Has(string text) => Action.Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    public class AuditPageViewModel
    {
        public AuditFilter Filter { get; set; } = new();
        public List<AuditEntryViewModel> Items { get; set; } = new();
        public List<SelectListItem> Actors { get; set; } = new();
        public List<SelectListItem> Actions { get; set; } = new();
        public List<SelectListItem> EntityTypes { get; set; } = new();
        public int Total { get; set; }
        public int PageNumber { get; set; } = 1;
        public int TotalPages { get; set; } = 1;
    }
}