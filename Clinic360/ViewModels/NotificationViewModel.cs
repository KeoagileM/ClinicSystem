using System;

namespace Clinic360.ViewModels
{
    public class NotificationViewModel
    {
        public int NotificationId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
        public bool IsRead { get; set; }

        // Tracking info
        public string SenderName { get; set; } = string.Empty;
        public string ReceiverName { get; set; } = string.Empty;

        public string TimeAgo
        {
            get
            {
                var span = DateTimeOffset.UtcNow - CreatedAt;
                if (span.TotalMinutes < 1) return "just now";
                if (span.TotalMinutes < 60) return Ago((int)span.TotalMinutes, "minute");
                if (span.TotalHours < 24) return Ago((int)span.TotalHours, "hour");
                return Ago((int)span.TotalDays, "day");
            }
        }

        private static string Ago(int value, string unit) => $"{value} {unit}{(value == 1 ? "" : "s")} ago";
    }
}