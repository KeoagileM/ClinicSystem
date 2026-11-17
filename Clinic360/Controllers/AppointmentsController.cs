using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    [Authorize]
    public class AppointmentsController : Controller
    {
        private readonly DatabaseService _dbService;

        public AppointmentsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index()
        {
            var appointments = _dbService.GetAppointments();

            // Pass dropdown data to the view via ViewBag
            ViewBag.Patients = _dbService.GetPatientsForDropdown();
            ViewBag.Doctors = _dbService.GetDoctorsForDropdown();

            return View(appointments);
        }

        [HttpPost]
        public IActionResult Create(int patientId, int doctorId, DateTime date, string time, string reason)
        {
            if (patientId > 0 && doctorId > 0)
            {
                // Combine date and time
                var startTime = DateTime.Parse($"{date:yyyy-MM-dd} {time}");
                _dbService.CreateAppointment(patientId, doctorId, startTime, reason);
            }

            // Redirect back to the list to see the new appointment
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult UpdateStatus(int id, string status)
        {
            _dbService.UpdateAppointmentStatus(id, status);
            return RedirectToAction("Index");
        }
    }
}
