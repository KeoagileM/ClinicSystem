using Clinic360.API.DTOs;
using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Patient")]
    public class MedicalRecordsController : ControllerBase
    {
        private static readonly object NoProfile = new { message = "Patient profile not found." };

        private readonly DatabaseService _db;
        private readonly ILogger<MedicalRecordsController> _logger;

        public MedicalRecordsController(DatabaseService db, ILogger<MedicalRecordsController> logger)
        {
            _db = db;
            _logger = logger;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        private int? CurrentPatientId => _db.GetPatientIdByUserId(UserId);

        // GET api/medicalrecords?search=panado
        [HttpGet]
        public IActionResult GetMyMedicalRecords([FromQuery] string? search)
        {
            var patientId = CurrentPatientId;
            if (patientId == null) return NotFound(NoProfile);

            var records = _db.GetPatientRecords(patientId.Value);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                bool Has(string? text) => text?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

                records = records.Where(r =>
                        Has(r.Diagnosis) || Has(r.DoctorName) || Has(r.Reason) ||
                        r.Items.Any(i => Has(i.MedicationName)))
                    .ToList();
            }

            return Ok(records.Select(ToDto).ToList());
        }

        // GET api/medicalrecords/12
        [HttpGet("{id:int}", Name = "GetMedicalRecord")]
        public IActionResult GetMedicalRecord(int id)
        {
            var patientId = CurrentPatientId;
            if (patientId == null) return NotFound(NoProfile);

            // The query is filtered by patient, so someone else's id simply returns nothing.
            var record = _db.GetPatientRecords(patientId.Value, id).FirstOrDefault();
            if (record == null) return NotFound(new { message = "Medical record not found." });

            Audit("Viewed Medical Record", id);
            return Ok(ToDto(record));
        }

        // GET api/medicalrecords/latest : 204 when the patient has no consultations yet
        [HttpGet("latest")]
        public IActionResult GetLatest()
        {
            var patientId = CurrentPatientId;
            if (patientId == null) return NotFound(NoProfile);

            var latest = _db.GetPatientRecords(patientId.Value).FirstOrDefault();
            return latest == null ? NoContent() : Ok(ToDto(latest));
        }

        // GET api/medicalrecords/summary
        [HttpGet("summary")]
        public IActionResult GetSummary()
        {
            var patientId = CurrentPatientId;
            if (patientId == null) return NotFound(NoProfile);

            var records = _db.GetPatientRecords(patientId.Value);
            var last = records.FirstOrDefault();

            return Ok(new MedicalRecordSummaryDto
            {
                TotalConsultations = records.Count,
                TotalPrescribedItems = records.Sum(r => r.Items.Count),
                LastVisit = last?.Date,
                LastDoctorName = last?.DoctorName,
                LastDiagnosis = last?.Diagnosis,
                Allergies = _db.GetPatientAllergies(patientId.Value)
            });
        }

        // GET api/medicalrecords/prescriptions : every medicine ever prescribed, newest first
        [HttpGet("prescriptions")]
        public IActionResult GetPrescriptions()
        {
            var patientId = CurrentPatientId;
            if (patientId == null) return NotFound(NoProfile);

            var medicines = _db.GetPatientRecords(patientId.Value)
                .SelectMany(r => r.Items.Select(i => new PrescribedMedicationDto
                {
                    ConsultationId = r.ConsultationId,
                    PrescribedAt = i.PrescribedAt,
                    DoctorName = r.DoctorName,
                    Diagnosis = r.Diagnosis,
                    MedicationName = i.MedicationName,
                    DosageInstructions = i.DosageInstructions,
                    Quantity = i.Quantity,
                    Form = i.Form
                }))
                .OrderByDescending(m => m.PrescribedAt)
                .ToList();

            return Ok(medicines);
        }

        // ------------------------------------------------------------------

        private static MedicalRecordDto ToDto(PatientRecord r) => new()
        {
            ConsultationId = r.ConsultationId,
            AppointmentId = r.AppointmentId,
            Date = r.Date,
            DoctorId = r.DoctorId,
            DoctorName = r.DoctorName,
            Specialization = r.Specialization,
            Reason = r.Reason,
            Diagnosis = r.Diagnosis,
            Prescriptions = r.Items.Select(i => new PrescriptionItemDto
            {
                MedicationName = i.MedicationName,
                DosageInstructions = i.DosageInstructions,
                Quantity = i.Quantity,
                Form = i.Form,
                NappiCode = i.NappiCode,
                PrescribedAt = i.PrescribedAt
            }).ToList()
        };

        // Logging must never make the request fail.
        private void Audit(string action, int consultationId)
        {
            try { _db.LogAudit(UserId, action, "Consultation", consultationId.ToString()); }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Audit log failed for {Action} on consultation {Id}.", action, consultationId);
            }
        }
    }
}