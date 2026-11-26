using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Doctor")]
    public class DoctorController : Controller
    {
        private readonly DatabaseService _dbService;

        public DoctorController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Overview()
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";
            var doctorName = User.FindFirstValue(ClaimTypes.Name) ?? "Doctor";

            // Clean up the name for display (e.g., "dr.maya" -> "Dr. Maya")
            var displayName = email.Split('@')[0].Replace("dr.", "");
            displayName = "Dr. " + char.ToUpper(displayName[0]) + displayName.Substring(1);

            // Fetch today's appointments for this doctor
            var todayAppointments = _dbService.GetAppointmentsByDoctorEmail(email, DateTime.Today);

            // Calculate Stats
            var total = todayAppointments?.Count ?? 0;
            var completed = todayAppointments?.Count(a => a.Status == "Completed") ?? 0;
            var remaining = total - completed;

            // Find the "Up Next" patient (the first patient who is CheckedIn or Confirmed)
            var upNext = todayAppointments?
                .Where(a => a.Status == "CheckedIn") // Changed from Confirmed/CheckedIn
                .OrderBy(a => a.StartTime)
                .FirstOrDefault();

            ViewBag.DoctorName = displayName;
            ViewBag.Total = total;
            ViewBag.Completed = completed;
            ViewBag.Remaining = remaining;
            ViewBag.UpNext = upNext;

            return View(todayAppointments ?? new List<Clinic360.ViewModels.AppointmentViewModel>());
        }
    }
}