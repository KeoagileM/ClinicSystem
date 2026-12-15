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
    public class AppointmentsController : ControllerBase
    {
        // Same opening hours as the reception desk. Slots are every 30 minutes.
        private static readonly TimeSpan OpeningTime = new(8, 0, 0);
        private static readonly TimeSpan LastSlot = new(18, 0, 0);
        private static readonly TimeSpan SlotLength = TimeSpan.FromMinutes(30);

        // A patient cannot cancel or move an appointment that starts sooner than this.
        private static readonly TimeSpan MinNotice = TimeSpan.FromHours(2);
        private const int MaxDaysAhead = 180;

        private readonly DatabaseService _db;
        private readonly ILogger<AppointmentsController> _logger;

        public AppointmentsController(DatabaseService db, ILogger<AppointmentsController> logger)
        {
            _db = db;
            _logger = logger;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        private string Email => User.FindFirstValue(ClaimTypes.Email) ?? "";
        private int? CurrentPatientId => _db.GetPatientIdByUserId(UserId);

        private static readonly object NoProfile = new { message = "Patient profile not found." };

        // ------------------------------------------------------------------
        // READ
        // ------------------------------------------------------------------

        // GET api/appointments : every appointment of the logged-in patient, newest first
        [HttpGet]
        public IActionResult GetMyAppointments()
        {
            var patientId = CurrentPatientId;
            if (patientId == null) return NotFound(NoProfile);

            return Ok(_db.GetPatientAppointments(patientId.Value).Select(ToDto).ToList());
        }

        // GET api/appointments/5
        [HttpGet("{id:int}", Name = "GetAppointment")]
        public IActionResult GetAppointment(int id)
        {
            var patientId = CurrentPatientId;
            if (patientId == null) return NotFound(NoProfile);

            var appointment = _db.GetPatientAppointment(patientId.Value, id);
            return appointment == null
                ? NotFound(new { message = "Appointment not found." })
                : Ok(ToDto(appointment));
        }

        // GET api/appointments/next : for the dashboard card. 204 when there is none.
        [HttpGet("next")]
        public IActionResult GetNextAppointment()
        {
            var patientId = CurrentPatientId;
            if (patientId == null) return NotFound(NoProfile);

            var next = _db.GetNextPatientAppointment(patientId.Value);
            return next == null ? NoContent() : Ok(ToDto(next));
        }

        // GET api/appointments/availability?doctorId=2&date=2026-12-11
        // Every 30 minute slot of that day, with IsAvailable true/false.
        [HttpGet("availability")]
        public IActionResult GetAvailability([FromQuery] int doctorId, [FromQuery] DateTime date)
        {
            if (doctorId <= 0) return BadRequest(new { message = "Please choose a doctor." });
            if (date == default) return BadRequest(new { message = "Please choose a date." });

            var day = date.Date;
            if (day < Clinic360.Services.DatabaseService.ClinicToday)
                return BadRequest(new { message = "Please choose today or a future date." });
            if (day > Clinic360.Services.DatabaseService.ClinicToday.AddDays(MaxDaysAhead))
                return BadRequest(new { message = $"Appointments can only be booked up to {MaxDaysAhead} days ahead." });

            if (!_db.DoctorIsBookable(doctorId))
                return BadRequest(new { message = "That doctor is not available for booking." });

            var patientId = CurrentPatientId;
            if (patientId == null) return NotFound(NoProfile);

            // Taken by the doctor's other patients OR by this patient's own appointments
            var busy = _db.GetBusyIntervals(doctorId, patientId.Value, day);
            var now = Clinic360.Services.DatabaseService.ClinicNow;
            var slots = new List<AppointmentSlotDto>();

            for (var t = OpeningTime; t <= LastSlot; t += SlotLength)
            {
                var start = day.Add(t);
                var from = DatabaseService.FromClinicTime(start);
                var to = DatabaseService.FromClinicTime(start.Add(SlotLength));

                slots.Add(new AppointmentSlotDto
                {
                    StartTime = start,
                    Time = start.ToString("HH:mm"),
                    IsAvailable = start > now && !busy.Any(b => b.Start < to && b.End > from)
                });
            }

            return Ok(slots);
        }

        // ------------------------------------------------------------------
        // BOOK
        // ------------------------------------------------------------------

        // POST api/appointments
        [HttpPost]
        public IActionResult BookAppointment([FromBody] CreateAppointmentRequest request)
        {
            var start = Normalise(request.StartTime);

            var error = ValidateStart(start);
            if (error != null) return BadRequest(new { message = error });

            if (!_db.DoctorIsBookable(request.DoctorId))
                return BadRequest(new { message = "That doctor is not available for booking." });

            var patientId = CurrentPatientId;
            if (patientId == null) return NotFound(NoProfile);

            var reason = string.IsNullOrWhiteSpace(request.Reason) ? "General Consultation" : request.Reason.Trim();

            // Inside one serializable transaction: checks the doctor AND the patient for overlaps
            var id = _db.TryBookAppointment(patientId.Value, request.DoctorId, start, reason);
            if (id == null)
                return Conflict(new { message = "That time is no longer available. Please choose another slot." });

            Audit("Appointment Created", id.Value);
            NotifyDoctor(request.DoctorId, "New appointment booked",
                $"{PatientName()} booked {start:dddd, dd MMM yyyy 'at' HH:mm}. Reason: {reason}");

            var created = _db.GetPatientAppointment(patientId.Value, id.Value)!;
            return CreatedAtRoute("GetAppointment", new { id = id.Value }, ToDto(created));
        }

        // ------------------------------------------------------------------
        // RESCHEDULE / CANCEL
        // ------------------------------------------------------------------

        // PUT api/appointments/5/reschedule   { "startTime": "2026-12-12T10:30:00" }
        [HttpPut("{id:int}/reschedule")]
        public IActionResult Reschedule(int id, [FromBody] RescheduleAppointmentRequest request)
        {
            var start = Normalise(request.StartTime);

            var error = ValidateStart(start);
            if (error != null) return BadRequest(new { message = error });

            var patientId = CurrentPatientId;
            if (patientId == null) return NotFound(NoProfile);

            switch (_db.ReschedulePatientAppointment(patientId.Value, id, start, MinNotice))
            {
                case PatientAppointmentResult.NotFound:
                    return NotFound(new { message = "Appointment not found." });
                case PatientAppointmentResult.NotAllowed:
                    return Conflict(new { message = NotAllowedMessage("rescheduled") });
                case PatientAppointmentResult.Clash:
                    return Conflict(new { message = "That time is no longer available. Please choose another slot." });
            }

            var updated = _db.GetPatientAppointment(patientId.Value, id)!;
            Audit("Appointment Rescheduled", id);
            NotifyDoctor(updated.DoctorId, "Appointment rescheduled",
                $"{PatientName()} moved their appointment to {start:dddd, dd MMM yyyy 'at' HH:mm}.");

            return Ok(ToDto(updated));
        }

        // PUT api/appointments/5/cancel
        [HttpPut("{id:int}/cancel")]
        public IActionResult Cancel(int id)
        {
            var patientId = CurrentPatientId;
            if (patientId == null) return NotFound(NoProfile);

            switch (_db.CancelPatientAppointment(patientId.Value, id, MinNotice))
            {
                case PatientAppointmentResult.NotFound:
                    return NotFound(new { message = "Appointment not found." });
                case PatientAppointmentResult.NotAllowed:
                    return Conflict(new { message = NotAllowedMessage("cancelled") });
            }

            var cancelled = _db.GetPatientAppointment(patientId.Value, id)!;
            Audit("Appointment Cancelled", id);
            NotifyDoctor(cancelled.DoctorId, "Appointment cancelled",
                $"{PatientName()} cancelled their appointment on {cancelled.StartTime.LocalDateTime:dddd, dd MMM yyyy 'at' HH:mm}.");

            return Ok(ToDto(cancelled));
        }

        // ------------------------------------------------------------------
        // HELPERS
        // ------------------------------------------------------------------

        private static AppointmentDto ToDto(PatientAppointmentRow a)
        {
            var open = a.Status is "Requested" or "Confirmed";
            var canChange = open && a.StartTime >= DateTimeOffset.Now + MinNotice;

            return new AppointmentDto
            {
                AppointmentId = a.AppointmentId,
                DoctorId = a.DoctorId,
                DoctorName = a.DoctorName,
                Specialization = a.Specialization,
                StartTime = a.StartTime,
                EndTime = a.EndTime,
                Status = a.Status,
                Reason = a.Reason,
                CanCancel = canChange,
                CanReschedule = canChange
            };
        }

        /// <summary>Clinic local time, seconds dropped. A "Z" (UTC) value is converted to local time.</summary>
        private static DateTime Normalise(DateTime value)
        {
            if (value.Kind == DateTimeKind.Utc) value = DatabaseService.ToClinicTime(value);
            return new DateTime(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0, DateTimeKind.Unspecified);
        }

        private static string? ValidateStart(DateTime start)
        {
            if (start.Minute % 30 != 0)
                return "Appointments start on the hour or half hour.";
            if (start.TimeOfDay < OpeningTime || start.TimeOfDay > LastSlot)
                return "Appointments must start between 08:00 and 18:00.";
            if (start <= Clinic360.Services.DatabaseService.ClinicNow)
                return "Please select a future appointment time.";
            if (start > Clinic360.Services.DatabaseService.ClinicToday.AddDays(MaxDaysAhead + 1))
                return $"Appointments can only be booked up to {MaxDaysAhead} days ahead.";
            return null;
        }

        private static string NotAllowedMessage(string verb) =>
            $"This appointment can no longer be {verb} in the app. It may already be checked in, finished, " +
            $"or start within {(int)MinNotice.TotalHours} hours. Please contact the clinic.";

        private string PatientName() => _db.GetUserDisplayName(Email);

        // Logging and notifying must never make the booking itself fail.
        private void Audit(string action, int appointmentId)
        {
            try
            {
                _db.LogAudit(UserId, action, "Appointment", appointmentId.ToString(), _db.DescribeAppointment(appointmentId));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Audit log failed for {Action} on appointment {Id}.", action, appointmentId);
            }
        }

        private void NotifyDoctor(int doctorId, string title, string message)
        {
            try
            {
                var doctorUserId = _db.GetDoctorUserId(doctorId);
                if (string.IsNullOrEmpty(doctorUserId) || string.IsNullOrEmpty(Email)) return;

                _db.SendNotification(Email, doctorUserId,
                    title.Length > 150 ? title[..150] : title,
                    message.Length > 500 ? message[..500] : message,
                    "Appointment");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not notify doctor {DoctorId}.", doctorId);
            }
        }
    }
}
