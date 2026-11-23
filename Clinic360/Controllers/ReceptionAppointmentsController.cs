using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Receptionist")]
    public class ReceptionAppointmentsController : Controller
    {
        private readonly DatabaseService _dbService;

        public ReceptionAppointmentsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index(DateTime? date)
        {
            var targetDate = date ?? DateTime.Today;

            // 1. Fetch appointments for the LIST view (filtered by the specific selected date)
            var dailyAppointments = _dbService.GetAppointmentsByDate(targetDate);

            // 2. Fetch appointments for the CALENDAR view (Monday to Sunday of the current week)
            var startOfWeek = targetDate.AddDays(-1 * ((7 + (targetDate.DayOfWeek - DayOfWeek.Monday)) % 7));
            var endOfWeek = startOfWeek.AddDays(7);
            var weeklyAppointments = _dbService.GetAppointmentsForWeek(startOfWeek, endOfWeek);

            ViewBag.Patients = _dbService.GetPatientsForDropdown();
            ViewBag.Doctors = _dbService.GetDoctorsForDropdown();
            ViewBag.DoctorFilters = _dbService.GetDoctorsForFilter();
            ViewBag.SelectedDate = targetDate;

            // Pass the weekly data to the view
            ViewBag.WeeklyAppointments = weeklyAppointments;

            // The Model is the daily appointments for the list view
            return View(dailyAppointments);
        }

        [HttpPost]
        public IActionResult Create(int patientId, int doctorId, DateTime date, string time, string reason)
        {
            if (patientId > 0 && doctorId > 0)
            {
                var startTime = DateTime.Parse($"{date:yyyy-MM-dd} {time}");
                _dbService.CreateAppointment(patientId, doctorId, startTime, reason);

                // Get the logged in user (we use NameIdentifier, but if it's missing, we pass empty)
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

                _dbService.LogAudit(userId, "Created Appointment", "Appointment", "New");
            }

            return RedirectToAction("Index", new { date = date.ToString("yyyy-MM-dd") });
        }

        [HttpPost]
        public IActionResult UpdateStatus(int id, string status, DateTime? returnDate)
        {
            _dbService.UpdateAppointmentStatus(id, status);
            return RedirectToAction("Index", new { date = returnDate?.ToString("yyyy-MM-dd") });
        }
    }
}