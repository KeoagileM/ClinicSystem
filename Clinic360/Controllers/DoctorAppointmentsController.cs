using System.Security.Claims;
using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Doctor")]
    public class DoctorAppointmentsController : Controller
    {
        private readonly DatabaseService _dbService;

        public DoctorAppointmentsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        /// <param name="date">Day to show (list view) or any day inside the week to show (calendar view).</param>
        /// <param name="view">"list" (default) or "calendar".</param>
        public IActionResult Index(DateTime? date, string? view)
        {
            var targetDate = (date ?? Clinic360.Services.DatabaseService.ClinicToday).Date;
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";

            var appointments = _dbService.GetAppointmentsByDoctorEmail(email, targetDate);

            // Monday-based week; end date is exclusive.
            var startOfWeek = targetDate.AddDays(-1 * ((7 + (targetDate.DayOfWeek - DayOfWeek.Monday)) % 7));
            var endOfWeek = startOfWeek.AddDays(7);

            ViewBag.SelectedDate = targetDate;
            ViewBag.View = view == "calendar" ? "calendar" : "list";
            ViewBag.WeeklyAppointments = _dbService.GetAppointmentsForWeekByDoctorEmail(email, startOfWeek, endOfWeek);

            return View(appointments);
        }
    }
}
