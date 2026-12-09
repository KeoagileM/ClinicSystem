using System;
using System.Collections.Generic;

namespace Clinic360.API.Models;

public partial class Notification
{
    public int NotificationId { get; set; }

    public string? UserId { get; set; }

    public string Title { get; set; } = null!;

    public string Message { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; }

    public string? SenderUserId { get; set; }

    public string? ReceiverUserId { get; set; }

    public string Type { get; set; } = null!;

    public DateTimeOffset? ReadAt { get; set; }

    public virtual AspNetUser? User { get; set; }
}
