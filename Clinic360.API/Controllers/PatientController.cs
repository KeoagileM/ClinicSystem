using Clinic360.API.DTOs;
using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using System.Security.Claims;

namespace Clinic360.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Patient")]
    public class PatientsController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly DatabaseService _db;
        private readonly ILogger<PatientsController> _logger;

        public PatientsController(IConfiguration configuration, DatabaseService db, ILogger<PatientsController> logger)
        {
            _configuration = configuration;
            _db = db;
            _logger = logger;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        // GET api/patients/me
        [HttpGet("me")]
        public async Task<IActionResult> GetMyProfile()
        {
            var profile = await LoadProfileAsync(UserId);
            return profile == null
                ? NotFound(new { message = "Patient profile not found." })
                : Ok(profile);
        }

        // PUT api/patients/me
        [HttpPut("me")]
        public async Task<IActionResult> UpdateMyProfile([FromBody] UpdateProfileRequest request)
        {
            var firstName = request.FirstName.Trim();
            var lastName = request.LastName.Trim();
            var phone = request.PhoneNumber.Trim();
            var dob = request.DateOfBirth.Date;
            var allergies = string.IsNullOrWhiteSpace(request.Allergies) ? "None" : request.Allergies.Trim();

            if (firstName.Length == 0 || lastName.Length == 0)
                return BadRequest(new { message = "Please enter your first name and surname." });
            if (dob > DatabaseService.ClinicToday)
                return BadRequest(new { message = "Date of birth cannot be in the future." });
            if (dob < DatabaseService.ClinicToday.AddYears(-120))
                return BadRequest(new { message = "Please enter a valid date of birth." });

            try
            {
                if (!_db.UpdatePatientProfile(UserId, firstName, lastName, phone, dob, allergies))
                    return NotFound(new { message = "Patient profile not found." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Profile update failed for user {UserId}.", UserId);
                return StatusCode(500, new { message = "An error occurred while updating your profile." });
            }

            Audit("Profile Updated", "Patient", UserId, "Patient updated their profile in the mobile app.");

            var updated = await LoadProfileAsync(UserId);
            return Ok(updated);
        }

        // PUT api/patients/me/password
        [HttpPut("me/password")]
        public IActionResult ChangePassword([FromBody] ChangePasswordRequest request)
        {
            if (!IsStrongPassword(request.NewPassword))
                return BadRequest(new { message = "Password must be at least 8 characters and include a number and a symbol." });

            if (request.NewPassword == request.CurrentPassword)
                return BadRequest(new { message = "Your new password must be different from your current password." });

            try
            {
                switch (_db.ChangePassword(UserId, request.CurrentPassword, request.NewPassword))
                {
                    case PasswordChangeResult.NotFound:
                        return NotFound(new { message = "Account not found." });
                    case PasswordChangeResult.WrongPassword:
                        Audit("Password Change Failed", "User", UserId, "Wrong current password.");
                        return BadRequest(new { message = "Your current password is incorrect." });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Password change failed for user {UserId}.", UserId);
                return StatusCode(500, new { message = "An error occurred while changing your password." });
            }

            Audit("Password Changed", "User", UserId, null);
            return Ok(new { message = "Password changed successfully." });
        }

        // ------------------------------------------------------------------

        private static bool IsStrongPassword(string password) =>
            password.Length >= 8
            && password.Any(char.IsDigit)
            && password.Any(c => !char.IsLetterOrDigit(c));

        // Logging must never make the request fail.
        private void Audit(string action, string entityType, string entityId, string? details)
        {
            try { _db.LogAudit(UserId, action, entityType, entityId, details); }
            catch (Exception ex) { _logger.LogWarning(ex, "Audit log failed for {Action}.", action); }
        }

        private async Task<PatientProfileDto?> LoadProfileAsync(string userId)
        {
            string connectionString = _configuration.GetConnectionString("DefaultConnection")!;

            const string sql = @"
                SELECT p.PatientId, p.PatientNumber, p.DateOfBirth,
                       p.PhoneNumber, p.Allergies,
                       u.Id AS UserId, u.FirstName, u.LastName, u.Email
                FROM Patients p
                INNER JOIN AspNetUsers u ON p.UserId = u.Id
                WHERE u.Id = @UserId";

            await using var connection = new NpgsqlConnection(connectionString);
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue("@UserId", userId);

            await connection.OpenAsync();
            await using var reader = await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync()) return null;

            return new PatientProfileDto
            {
                PatientId = reader.GetInt32(reader.GetOrdinal("PatientId")),
                PatientNumber = reader["PatientNumber"].ToString()!,
                UserId = reader["UserId"].ToString()!,
                FirstName = reader["FirstName"].ToString()!,
                LastName = reader["LastName"].ToString()!,
                Email = reader["Email"].ToString()!,
                PhoneNumber = reader["PhoneNumber"] as string ?? "",
                DateOfBirth = Convert.ToDateTime(reader["DateOfBirth"]),
                Allergies = reader["Allergies"] as string ?? ""
            };
        }
    }
}