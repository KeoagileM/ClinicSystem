using Clinic360.API.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Security.Claims;

namespace Clinic360.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Patient")]
    public class PatientsController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public PatientsController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpGet("me")]
        public async Task<IActionResult> GetMyProfile()
        {
            string userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")!;

            const string sql = @"
                SELECT p.PatientId, p.PatientNumber, p.DateOfBirth,
                       p.PhoneNumber, p.Allergies,
                       u.Id AS UserId, u.FirstName, u.LastName, u.Email
                FROM Patients p
                INNER JOIN AspNetUsers u ON p.UserId = u.Id
                WHERE u.Id = @UserId";

            await using var connection =
                new SqlConnection(connectionString);

            await using var command =
                new SqlCommand(sql, connection);

            command.Parameters.AddWithValue("@UserId", userId);

            await connection.OpenAsync();

            await using var reader = await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
                return NotFound(new { message = "Patient profile not found." });

            var profile = new PatientProfileDto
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

            return Ok(profile);
        }
    }
}