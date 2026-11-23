using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Doctor")]
    public class ClinicalRecordsController : Controller
    {
        private readonly DatabaseService _dbService;

        public ClinicalRecordsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index()
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";

            var patients = _dbService.GetCheckedInPatientsByDoctorEmail(email);

            // If there are patients, load the history for the first one
            if (patients.Any())
            {
                ViewBag.History = _dbService.GetConsultationHistory(patients.First().PatientId);
            }

            return View(patients);
        }

        [HttpPost]
        public IActionResult SaveConsultation(int appointmentId, string diagnosis, string medication, string dosage, int quantity)
        {
            if (appointmentId > 0)
            {
                _dbService.SaveConsultation(appointmentId, diagnosis, medication, dosage, quantity);

                // Audit the action
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
                _dbService.LogAudit(userId, "Created Consultation", "Consultation", appointmentId.ToString());
            }

            return RedirectToAction("Index");
        }
        

        [HttpGet]
        public IActionResult GetPatientHistory(int patientId)
        {
            var history = _dbService.GetConsultationHistory(patientId);
            return PartialView("_PatientConsultationsPartial", history);
        }
    }
}