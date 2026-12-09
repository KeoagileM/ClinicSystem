using Clinic360.API.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Clinic360.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Patient")]
    public class DoctorsController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public DoctorsController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpGet]
        public async Task<IActionResult> GetDoctors()
        {
            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")!;

            const string sql = @"
                SELECT d.DoctorId, d.Specialization,
                       u.FirstName, u.LastName, u.Email
                FROM Doctors d
                INNER JOIN AspNetUsers u ON d.UserId = u.Id
                WHERE d.IsActive = 1 AND u.IsActive = 1
                ORDER BY u.FirstName, u.LastName";

            var doctors = new List<DoctorDto>();

            await using var connection =
                new SqlConnection(connectionString);

            await using var command = new SqlCommand(sql, connection);

            await connection.OpenAsync();

            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                doctors.Add(new DoctorDto
                {
                    DoctorId = reader.GetInt32(reader.GetOrdinal("DoctorId")),
                    FullName = $"{reader["FirstName"]} {reader["LastName"]}",
                    Email = reader["Email"].ToString()!,
                    Specialization = reader["Specialization"] as string ?? "",
                    IsActive = true
                });
            }

            return Ok(doctors);
        }
    }
}