using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Receptionist")]
    [AutoValidateAntiforgeryToken]
    public class ReceptionAppointmentsController : Controller
    {
        private static readonly TimeSpan OpeningTime = new(8, 0, 0);
        private static readonly TimeSpan LastSlot = new(18, 0, 0);

        private readonly DatabaseService _dbService;

        public ReceptionAppointmentsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index(DateTime? date, string? view, int? patientId)
        {
            var targetDate = (date ?? Clinic360.Services.DatabaseService.ClinicToday).Date;
            var startOfWeek = targetDate.AddDays(-((7 + (targetDate.DayOfWeek - DayOfWeek.Monday)) % 7));

            ViewBag.Patients = _dbService.GetPatientsForDropdown();
            ViewBag.Doctors = _dbService.GetDoctorsForDropdown();
            ViewBag.DoctorFilters = _dbService.GetDoctorsForFilter();
            ViewBag.SelectedDate = targetDate;
            ViewBag.ViewMode = view == "week" ? "week" : "list";
            ViewBag.PreselectedPatient = patientId;
            ViewBag.WeeklyAppointments = _dbService.GetAppointmentsForWeek(startOfWeek, startOfWeek.AddDays(7));

            return View(_dbService.GetAppointmentsByDate(targetDate));
        }

        [HttpPost]
        public IActionResult Create(int patientId, int doctorId, DateTime date, string time, string reason,
                                    DateTime? returnDate, string? view)
        {
            reason = reason?.Trim() ?? "";

            if (patientId <= 0 || doctorId <= 0)
                return Fail("Please choose a patient and a doctor.", returnDate, view);
            if (reason.Length == 0 || reason.Length > 250)
                return Fail("Please enter a reason of up to 250 characters.", returnDate, view);

            var error = ValidateSlot(date, time, out var startTime);
            if (error != null) return Fail(error, returnDate, view);

            var id = _dbService.TryBookAppointment(patientId, doctorId, startTime, reason);
            if (id == null)
                return Fail("That time clashes with another booking for this doctor or patient.", returnDate, view);

            Audit("Appointment Created", id.Value);
            TempData["Success"] = $"Appointment booked for {startTime:dd MMM yyyy 'at' HH:mm}.";
            return Back(startTime, view);
        }

        [HttpPost]
        public IActionResult Reschedule(int id, DateTime date, string time, DateTime? returnDate, string? view)
        {
            var error = ValidateSlot(date, time, out var startTime);
            if (error != null) return Fail(error, returnDate, view);

            if (!_dbService.TryRescheduleAppointment(id, startTime))
                return Fail("Could not reschedule: the slot is taken or the appointment can no longer be moved.", returnDate, view);

            Audit("Appointment Rescheduled", id);
            TempData["Success"] = $"Appointment moved to {startTime:dd MMM yyyy 'at' HH:mm}.";
            return Back(startTime, view);
        }

        [HttpPost]
        public IActionResult UpdateStatus(int id, string status, DateTime? returnDate, string? view, string? returnTo)
        {
            if (_dbService.TryReceptionStatusChange(id, status))
            {
                Audit(status switch
                {
                    "CheckedIn" => "Patient Checked In",
                    "Confirmed" => "Appointment Confirmed",
                    "NoShow" => "Patient No Show",
                    _ => "Appointment Cancelled"
                }, id);
                TempData["Success"] = "Appointment updated.";
            }
            else
            {
                TempData["Error"] = "That change is not allowed for this appointment.";
            }

            return returnTo == "overview"
                ? RedirectToAction("Overview", "Reception")
                : Back(returnDate, view);
        }

        private static string? ValidateSlot(DateTime date, string time, out DateTime startTime)
        {
            startTime = default;

            if (date == default || !TimeSpan.TryParseExact(time, new[] { @"hh\:mm", @"hh\:mm\:ss" },
                    CultureInfo.InvariantCulture, out var timeOfDay))
                return "Please enter a valid date and time.";

            if (timeOfDay < OpeningTime || timeOfDay > LastSlot)
                return "Appointments must start between 08:00 and 18:00.";

            startTime = date.Date.Add(timeOfDay);
            return startTime < Clinic360.Services.DatabaseService.ClinicNow ? "You cannot book a time in the past." : null;
        }

        private IActionResult Fail(string message, DateTime? returnDate, string? view)
        {
            TempData["Error"] = message;
            return Back(returnDate, view);
        }

        private IActionResult Back(DateTime? date, string? view)
            => RedirectToAction("Index", new { date = date?.ToString("yyyy-MM-dd"), view });

        private void Audit(string action, int appointmentId)
            => _dbService.LogAuditByEmail(User.FindFirstValue(ClaimTypes.Email), action, "Appointment",
                appointmentId.ToString(), _dbService.DescribeAppointment(appointmentId));
    }
}
