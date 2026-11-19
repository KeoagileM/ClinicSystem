using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Doctor")]
    public class DoctorNotificationsController : Controller
    {
        private readonly DatabaseService _dbService;

        public DoctorNotificationsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index()
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";

            // Get the inbox messages
            var notifications = _dbService.GetNotificationsByEmail(email);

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
    }
}