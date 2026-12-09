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
        private readonly DatabaseService _db;
        private readonly IConfiguration _configuration;

        public AppointmentsController(
            DatabaseService db,
            IConfiguration configuration)
        {
            _db = db;
            _configuration = configuration;
        }

        private async Task<int?> GetPatientId()
        {
            string userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")!;

            await using var connection = new SqlConnection(connectionString);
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

            int? patientId = await GetPatientId();

            if (patientId == null)
                return NotFound(new { message = "Patient profile not found." });

            int? appointmentId = _db.TryBookAppointment(
                patientId.Value,
                request.DoctorId,
                request.StartTime,
                request.Reason);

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