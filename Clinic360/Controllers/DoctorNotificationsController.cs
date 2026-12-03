using System.Security.Claims;
using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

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

        private string Email => User.FindFirstValue(ClaimTypes.Email) ?? "";

        public IActionResult Index()
        {
            return View(_dbService.GetNotificationsByEmail(Email));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult MarkRead(int id)
        {
            // Only succeeds if the notification belongs to the logged-in doctor.
            _dbService.MarkNotificationAsRead(id, Email);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult MarkAllRead()
        {
            _dbService.MarkAllNotificationsAsReadByEmail(Email);
            return RedirectToAction(nameof(Index));
        }
    }
}