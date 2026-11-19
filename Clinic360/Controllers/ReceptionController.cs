using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Receptionist")]
    public class ReceptionController : Controller
    {
        private readonly DatabaseService _dbService;

        public ReceptionController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Overview()
        {
            // 1. Get the logged-in user's email
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";

            // 2. Fetch the display name
            ViewBag.UserName = _dbService.GetUserDisplayName(email);

            // 3. Get today's appointments
            var todayAppointments = _dbService.GetAppointmentsByDate(DateTime.Today);

            return View(todayAppointments);
        }
    }
}