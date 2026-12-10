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
    public class MedicalRecordsController : ControllerBase
    {
        private readonly DatabaseService _db;
        private readonly IConfiguration _configuration;

        public MedicalRecordsController(DatabaseService db, IConfiguration configuration)
        {
            _db = db;
            _configuration = configuration;
        }

        [HttpGet]
        public async Task<IActionResult> GetMyMedicalRecords()
        {
            string userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
            string connectionString = _configuration.GetConnectionString("DefaultConnection")!;

            int? patientId;
            await using (var connection = new SqlConnection(connectionString))
            await using (var command = new SqlCommand(
                "SELECT PatientId FROM Patients WHERE UserId = @UserId", connection))
            {
                command.Parameters.AddWithValue("@UserId", userId);
                await connection.OpenAsync();
                object? result = await command.ExecuteScalarAsync();
                patientId = result == null || result == DBNull.Value ? null : Convert.ToInt32(result);
            }

            if (patientId == null)
                return NotFound(new { message = "Patient profile not found." });

            // The doctor side already knows how to load consultations together with their
            // prescriptions. Re-using it means the patient app now receives the medicines too
            // (before, the list of prescriptions was always sent empty).
            var records = _db.GetConsultationHistory(patientId.Value)
                .Select(h => new MedicalRecordDto
                {
                    ConsultationId = h.ConsultationId,
                    Date = h.Date,
                    DoctorName = h.DoctorName,
                    Diagnosis = h.Diagnosis,
                    Prescriptions = h.Items.Select(i => new PrescriptionItemDto
                    {
                        MedicationName = i.MedicationName,
                        DosageInstructions = i.DosageInstructions,
                        Quantity = i.Quantity
                    }).ToList()
                })
                .ToList();

            return Ok(records);
        }
    }
}
