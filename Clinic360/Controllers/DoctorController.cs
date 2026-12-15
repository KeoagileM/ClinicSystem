using System.Security.Claims;
using Clinic360.Services;
using Clinic360.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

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
            var summary = _dbService.GetDoctorLayoutSummary(email);

            var today = _dbService.GetAppointmentsByDoctorEmail(email, Clinic360.Services.DatabaseService.ClinicToday)
                        ?? new List<AppointmentViewModel>();

            // Cancelled / no-show appointments don't count towards the day's workload.
            var active = today.Where(a => AppointmentStatus.CountsTowardsWorkload(a.Status)).ToList();
            var total = active.Count;
            var completed = active.Count(a => a.Status == AppointmentStatus.Completed);

            var upNext = active
                .Where(a => a.Status == AppointmentStatus.CheckedIn || a.Status == AppointmentStatus.InProgress)
                .OrderBy(a => a.StartTime)
                .FirstOrDefault();

            var hour = Clinic360.Services.DatabaseService.ClinicNow.Hour;
            ViewBag.Greeting = hour < 12 ? "Good morning" : hour < 17 ? "Good afternoon" : "Good evening";
            ViewBag.DoctorName = summary.DisplayName;
            ViewBag.Total = total;
            ViewBag.Completed = completed;
            ViewBag.Remaining = total - completed;
            ViewBag.CheckedIn = active.Count(a => a.Status == AppointmentStatus.CheckedIn);
            ViewBag.Unread = summary.Unread;
            ViewBag.UpNext = upNext;

            return View(today);
        }
    }
}
