using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Receptionist")]
    public class ReceptionNotificationsController : Controller
    {
        private readonly DatabaseService _dbService;

        public ReceptionNotificationsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index()
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";

            // TEMPORARY DEBUG: See the exact email the system is using
            Console.WriteLine("==================");
            Console.WriteLine("LOGGED IN EMAIL: " + email);
            Console.WriteLine("==================");

            var notifications = _dbService.GetNotificationsByEmail(email);
            ViewBag.Doctors = _dbService.GetDoctorsForNotification();

            return View(notifications);
        }

        [HttpPost]
        public IActionResult MarkRead(int id)
        {
            _dbService.MarkNotificationAsRead(id);
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult MarkAllRead()
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";
            _dbService.MarkAllNotificationsAsReadByEmail(email);
            return RedirectToAction("Index");
        }

        // GET: /ReceptionNotifications/Sent
        public IActionResult Sent()
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";
            var sentMessages = _dbService.GetSentNotifications(email);
            return View(sentMessages);
        }

        // POST: /ReceptionNotifications/Send
        [HttpPost]
        public IActionResult Send(string receiverUserId, string title, string message, string type)
        {
            var senderEmail = User.FindFirstValue(ClaimTypes.Email) ?? "";
            _dbService.SendNotification(senderEmail, receiverUserId, title, message, type);
            return RedirectToAction("Sent");
        }
    }
}