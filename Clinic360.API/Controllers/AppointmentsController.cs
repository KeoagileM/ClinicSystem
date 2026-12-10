using Clinic360.API.DTOs;
using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Security.Claims;

namespace Clinic360.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Patient")]
    public class AppointmentsController : ControllerBase
    {
        // Same opening hours the reception desk uses.
        private static readonly TimeSpan OpeningTime = new(8, 0, 0);
        private static readonly TimeSpan LastSlot = new(18, 0, 0);

        private readonly DatabaseService _db;
        private readonly IConfiguration _configuration;

        public AppointmentsController(
            DatabaseService db,
            IConfiguration configuration)
        {
            _db = db;
            _configuration = configuration;
        }

        private string ConnectionString =>
            _configuration.GetConnectionString("DefaultConnection")!;

        private async Task<int?> GetPatientId()
        {
            string userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            await using var connection = new SqlConnection(ConnectionString);
            await using var command = new SqlCommand(
                "SELECT PatientId FROM Patients WHERE UserId = @UserId",
                connection);

            command.Parameters.AddWithValue("@UserId", userId);

            await connection.OpenAsync();

            object? result = await command.ExecuteScalarAsync();

            return result == null || result == DBNull.Value
                ? null
                : Convert.ToInt32(result);
        }

        private async Task<bool> DoctorIsBookable(int doctorId)
        {
            await using var connection = new SqlConnection(ConnectionString);
            await using var command = new SqlCommand(@"
                SELECT COUNT(1)
                FROM Doctors d
                INNER JOIN AspNetUsers u ON d.UserId = u.Id
                WHERE d.DoctorId = @DoctorId AND d.IsActive = 1 AND u.IsActive = 1",
                connection);

            command.Parameters.AddWithValue("@DoctorId", doctorId);

            await connection.OpenAsync();

            return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
        }

        [HttpGet]
        public async Task<IActionResult> GetMyAppointments()
        {
            int? patientId = await GetPatientId();

            if (patientId == null)
                return NotFound(new { message = "Patient profile not found." });

            var appointments = _db.GetAppointmentsByPatientId(patientId.Value);

            var result = appointments.Select(a => new AppointmentDto
            {
                AppointmentId = a.AppointmentId,
                DoctorName = a.DoctorName,
                StartTime = a.StartTime,
                EndTime = a.StartTime.AddMinutes(30),
                Status = a.Status,
                Reason = a.Reason
            }).ToList();

            return Ok(result);
        }

        [HttpPost]
        public async Task<IActionResult> BookAppointment(
            CreateAppointmentRequest request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (request.StartTime <= DateTime.Now)
                return BadRequest(new
                {
                    message = "Please select a future appointment time."
                });

            if (request.StartTime.TimeOfDay < OpeningTime || request.StartTime.TimeOfDay > LastSlot)
                return BadRequest(new
                {
                    message = "Appointments must start between 08:00 and 18:00."
                });

            if (!await DoctorIsBookable(request.DoctorId))
                return BadRequest(new
                {
                    message = "That doctor is not available for booking."
                });

            int? patientId = await GetPatientId();

            if (patientId == null)
                return NotFound(new { message = "Patient profile not found." });

            string reason = string.IsNullOrWhiteSpace(request.Reason)
                ? "General Consultation"
                : request.Reason.Trim();

            int? appointmentId = _db.TryBookAppointment(
                patientId.Value,
                request.DoctorId,
                request.StartTime,
                reason);

            if (appointmentId == null)
                return Conflict(new
                {
                    message = "That appointment time is unavailable. Please choose another time."
                });

            return Ok(new
            {
                message = "Appointment booked successfully.",
                appointmentId = appointmentId.Value
            });
        }
    }
}
