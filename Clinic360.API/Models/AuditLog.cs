using System;
using System.Collections.Generic;

namespace Clinic360.API.Models;

public partial class AuditLog
{
    public int AuditLogId { get; set; }

    public string? UserId { get; set; }

    public string Action { get; set; } = null!;

    public string EntityType { get; set; } = null!;

    public string EntityId { get; set; } = null!;

    public DateTimeOffset Timestamp { get; set; }

    public string? Details { get; set; }

    public virtual AspNetUser? User { get; set; }
}
