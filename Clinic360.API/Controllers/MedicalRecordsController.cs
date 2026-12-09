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
    public class MedicalRecordsController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public MedicalRecordsController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpGet]
        public async Task<IActionResult> GetMyMedicalRecords()
        {
            string userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")!;

            const string sql = @"
                SELECT c.ConsultationId, c.CompletedAt, c.Diagnosis,
                       u.FirstName, u.LastName
                FROM Consultations c
                INNER JOIN Doctors d ON c.DoctorId = d.DoctorId
                INNER JOIN AspNetUsers u ON d.UserId = u.Id
                INNER JOIN Patients p ON c.PatientId = p.PatientId
                WHERE p.UserId = @UserId
                ORDER BY c.CompletedAt DESC";

            var records = new List<MedicalRecordDto>();

            await using var connection =
                new SqlConnection(connectionString);

            await using var command = new SqlCommand(sql, connection);

            command.Parameters.AddWithValue("@UserId", userId);

            await connection.OpenAsync();

            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                records.Add(new MedicalRecordDto
                {
                    ConsultationId = Convert.ToInt32(reader["ConsultationId"]),
                    Date = reader["CompletedAt"] == DBNull.Value
                        ? DateTimeOffset.MinValue
                        : (DateTimeOffset)reader["CompletedAt"],
                    DoctorName = $"{reader["FirstName"]} {reader["LastName"]}",
                    Diagnosis = reader["Diagnosis"] as string ?? "",
                    Prescriptions = new List<PrescriptionItemDto>()
                });
            }

            return Ok(records);
        }
    }
}