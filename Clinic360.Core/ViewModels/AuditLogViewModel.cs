using System;

namespace Clinic360.ViewModels
{
    public class AuditLogViewModel
    {
        public int AuditLogId { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string EntityType { get; set; } = string.Empty;
        public string EntityId { get; set; } = string.Empty;
        public DateTimeOffset Timestamp { get; set; }
    }
}