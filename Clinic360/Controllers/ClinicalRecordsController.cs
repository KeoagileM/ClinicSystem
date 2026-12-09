using System.Security.Claims;
using Clinic360.Services;
using Clinic360.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Doctor")]
    public class ClinicalRecordsController : Controller
    {
        private const int MaxDiagnosisLength = 1000;   // matches Consultations.Diagnosis
        private const int MaxPrescriptionLines = 10;

        private readonly DatabaseService _dbService;

        public ClinicalRecordsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        private string Email => User.FindFirstValue(ClaimTypes.Email) ?? "";
        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        public IActionResult Index(int? appointmentId)
        {
            var patients = _dbService.GetCheckedInPatientsByDoctorEmail(Email);

            // Pre-select the requested appointment (e.g. from "Start consultation"), else the first patient.
            var selected = patients.FirstOrDefault(p => p.AppointmentId == appointmentId) ?? patients.FirstOrDefault();

            var history = new List<ConsultationHistoryViewModel>();
            if (selected != null)
            {
                history = _dbService.GetConsultationHistory(selected.PatientId);
                _dbService.LogAudit(UserId, "Viewed Patient History", "Patient", selected.PatientId.ToString());
            }

            ViewBag.History = history;
            ViewBag.MedInfo = _dbService.GetMedicationListInfo();
            ViewBag.SelectedAppointmentId = selected?.AppointmentId;
            return View(patients);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult SaveConsultation(int appointmentId, string? diagnosis,
                                              string[]? medication, string[]? nappi, string[]? dosage, int[]? quantity)
        {
            diagnosis = diagnosis?.Trim();
            if (string.IsNullOrEmpty(diagnosis))
            {
                TempData["Error"] = "Please enter a diagnosis before completing the consultation.";
                return RedirectToAction(nameof(Index), new { appointmentId });
            }
            if (diagnosis.Length > MaxDiagnosisLength)
            {
                TempData["Error"] = $"The diagnosis is too long (maximum {MaxDiagnosisLength} characters).";
                return RedirectToAction(nameof(Index), new { appointmentId });
            }

            // Zip the parallel form arrays into prescription lines.
            var lines = new List<PrescriptionLine>();
            var meds = medication ?? Array.Empty<string>();
            for (int i = 0; i < meds.Length && i < MaxPrescriptionLines; i++)
            {
                if (string.IsNullOrWhiteSpace(meds[i])) continue;
                var dose = dosage != null && i < dosage.Length ? dosage[i] : null;
                var qty = quantity != null && i < quantity.Length ? quantity[i] : 1;
                var code = nappi != null && i < nappi.Length ? nappi[i] : null;   // set only when picked from the suggestions
                lines.Add(new PrescriptionLine(meds[i].Trim(), dose, qty, code));
            }

            // Ownership + status are enforced inside the transaction; the audit row is written there too.
            var ok = _dbService.SaveConsultation(Email, appointmentId, diagnosis, lines);

            if (ok) TempData["Success"] = "Consultation saved.";
            else TempData["Error"] = "Could not save. The appointment isn't checked in, was already completed, or isn't assigned to you.";

            return RedirectToAction(nameof(Index));
        }

        /// <summary>Autocomplete for the prescription form. Doctors only (class-level [Authorize]).</summary>
        [HttpGet]
        public IActionResult SearchMedications(string? q)
        {
            q = q?.Trim() ?? "";
            if (q.Length < 2 || q.Length > 60) return Json(Array.Empty<MedicationSuggestion>());
            return Json(_dbService.SearchMedications(q));
        }

        [HttpGet]
        public IActionResult GetPatientHistory(int patientId)
        {
            // Return a plain 403 (not Forbid()) so fetch() doesn't get redirected to the login page HTML.
            if (!_dbService.DoctorHasTreatedPatient(Email, patientId))
                return StatusCode(StatusCodes.Status403Forbidden);

            _dbService.LogAudit(UserId, "Viewed Patient History", "Patient", patientId.ToString());
            return PartialView("_PatientConsultationsPartial", _dbService.GetConsultationHistory(patientId));
        }
    }
}