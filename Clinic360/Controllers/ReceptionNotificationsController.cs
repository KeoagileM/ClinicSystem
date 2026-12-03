using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    // Reception can only SEND notifications. There is deliberately no inbox or "mark as read" here.
    [Authorize(Roles = "Receptionist")]
    [AutoValidateAntiforgeryToken]
    public class ReceptionNotificationsController : Controller
    {
        private static readonly string[] AllowedTypes = { "General", "Appointment", "Urgent" };

        private readonly DatabaseService _dbService;

        public ReceptionNotificationsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index()
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";
            ViewBag.Doctors = _dbService.GetDoctorsForNotification();
            return View(_dbService.GetSentNotifications(email));
        }

        // Keeps old links and bookmarks to /ReceptionNotifications/Sent working
        public IActionResult Sent() => RedirectToAction("Index");

        [HttpPost]
        public IActionResult Send(List<string> receiverUserIds, string title, string message, string type)
        {
            title = title?.Trim() ?? "";
            message = message?.Trim().Replace("\r\n", "\n") ?? "";

            var doctorIds = _dbService.GetDoctorsForNotification().Select(d => d.Value).ToHashSet();
            var receivers = (receiverUserIds ?? new List<string>())
                .Where(doctorIds.Contains)
                .Distinct()
                .ToList();

            if (receivers.Count == 0)
                TempData["Error"] = "Please select at least one doctor.";
            else if (title.Length == 0 || title.Length > 150)
                TempData["Error"] = "The title is required and may be up to 150 characters.";
            else if (message.Length == 0 || message.Length > 500)
                TempData["Error"] = "The message is required and may be up to 500 characters.";
            else if (!AllowedTypes.Contains(type))
                TempData["Error"] = "Please choose a valid notification type.";
            else
            {
                var senderEmail = User.FindFirstValue(ClaimTypes.Email) ?? "";
                if (string.IsNullOrEmpty(_dbService.GetUserIdByEmail(senderEmail)))
                {
                    TempData["Error"] = "Your account could not be found. Please sign in again.";
                }
                else
                {
                    foreach (var receiver in receivers)
                        _dbService.SendNotification(senderEmail, receiver!, title, message, type);

                    _dbService.LogAuditByEmail(senderEmail, "Notification Sent", "Notification", type,
                        $"\"{title}\" to {receivers.Count} doctor(s)");

                    TempData["Success"] = $"Notification sent to {receivers.Count} doctor{(receivers.Count == 1 ? "" : "s")}.";
                }
            }

            return RedirectToAction("Index");
        }
    }
}