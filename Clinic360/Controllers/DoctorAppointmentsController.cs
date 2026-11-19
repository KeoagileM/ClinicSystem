using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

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

        public IActionResult Index(DateTime? date)
        {
            var targetDate = date ?? DateTime.Today;
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";

            // 1. Get all appointments for this specific doctor (Read-only)
            var appointments = _dbService.GetAppointmentsByDoctorEmail(email, targetDate);

            // 2. Get weekly appointments for the calendar view
            var startOfWeek = targetDate.AddDays(-1 * ((7 + (targetDate.DayOfWeek - DayOfWeek.Monday)) % 7));
            var endOfWeek = startOfWeek.AddDays(7);
            var weeklyAppointments = _dbService.GetAppointmentsForWeekByDoctorEmail(email, startOfWeek, endOfWeek);

            ViewBag.SelectedDate = targetDate;
            ViewBag.WeeklyAppointments = weeklyAppointments;

            return View(appointments);
        }
    }
}