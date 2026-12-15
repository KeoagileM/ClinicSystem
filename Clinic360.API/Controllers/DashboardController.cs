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
    public class DashboardController : ControllerBase
    {
        // Same notice rule as the appointments controller.
        private static readonly TimeSpan MinNotice = TimeSpan.FromHours(2);
        private const int MedicationDays = 30;
        private const int MaxMedications = 5;

        private readonly DatabaseService _db;

        public DashboardController(DatabaseService db)
        {
            _db = db;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        private string Email => User.FindFirstValue(ClaimTypes.Email) ?? "";

        // GET api/dashboard
        [HttpGet]
        public IActionResult GetDashboard()
        {
            var patientId = _db.GetPatientIdByUserId(UserId);
            if (patientId == null)
                return NotFound(new { message = "Patient profile not found." });

            var fullName = _db.GetUserDisplayName(Email);
            var stats = _db.GetPatientDashboardStats(patientId.Value, UserId);
            var next = _db.GetNextPatientAppointment(patientId.Value);
            var records = _db.GetPatientRecords(patientId.Value);
            var last = records.FirstOrDefault();

            var since = DateTimeOffset.Now.AddDays(-MedicationDays);
            var medications = records
                .SelectMany(r => r.Items.Select(i => new DashboardMedicationDto
                {
                    MedicationName = i.MedicationName,
                    DosageInstructions = i.DosageInstructions,
                    Quantity = i.Quantity,
                    PrescribedAt = i.PrescribedAt,
                    DoctorName = r.DoctorName
                }))
                .Where(m => m.PrescribedAt >= since)
                .OrderByDescending(m => m.PrescribedAt)
                .Take(MaxMedications)
                .ToList();

            return Ok(new DashboardDto
            {
                PatientId = patientId.Value,
                PatientNumber = stats.PatientNumber,
                FullName = fullName,
                Initials = NameHelper.Initials(fullName),
                Allergies = _db.GetPatientAllergies(patientId.Value),
                UnreadNotifications = stats.UnreadNotifications,
                UpcomingAppointments = stats.UpcomingAppointments,
                NextAppointment = next == null ? null : ToAppointment(next),
                LastVisit = last == null ? null : new DashboardLastVisitDto
                {
                    ConsultationId = last.ConsultationId,
                    Date = last.Date,
                    DoctorName = last.DoctorName,
                    Diagnosis = last.Diagnosis
                },
                RecentMedications = medications
            });
        }

        private static DashboardAppointmentDto ToAppointment(PatientAppointmentRow a)
        {
            var start = a.StartTime; // already in clinic time
            var daysUntil = Math.Max(0, (start.Date - Clinic360.Services.DatabaseService.ClinicToday).Days);
            var open = a.Status is "Requested" or "Confirmed";
            var canChange = open && a.StartTime >= DateTimeOffset.Now + MinNotice;

            return new DashboardAppointmentDto
            {
                AppointmentId = a.AppointmentId,
                DoctorId = a.DoctorId,
                DoctorName = a.DoctorName,
                DoctorInitials = NameHelper.Initials(a.DoctorName.Replace("Dr. ", "")),
                Specialization = a.Specialization,
                StartTime = a.StartTime,
                Status = a.Status,
                Reason = a.Reason,
                DaysUntil = daysUntil,
                WhenLabel = daysUntil switch
                {
                    0 => "Today",
                    1 => "Tomorrow",
                    _ => $"In {daysUntil} days"
                },
                CanCancel = canChange,
                CanReschedule = canChange
            };
        }
    }
}
