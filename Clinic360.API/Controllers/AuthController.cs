using Clinic360.API.DTOs;
using Clinic360.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace Clinic360.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private const string PatientRole = "Patient";

        private readonly DatabaseService _db;
        private readonly IConfiguration _configuration;
        private readonly ILogger<AuthController> _logger;

        public AuthController(
            DatabaseService db,
            IConfiguration configuration,
            ILogger<AuthController> logger)
        {
            _db = db;
            _configuration = configuration;
            _logger = logger;
        }

        // POST: api/Auth/login
        [HttpPost("login")]
        public IActionResult Login([FromBody] LoginRequest request)
        {
            try
            {
                string email = request.Email.Trim();

                string? role = _db.Login(email, request.Password);

                if (string.IsNullOrWhiteSpace(role))
                {
                    return Unauthorized(new { message = "Invalid email or password." });
                }

                // This API belongs to the patient app. Staff use the web portal.
                if (!role.Equals(PatientRole, StringComparison.OrdinalIgnoreCase))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new
                    {
                        message = "This app is for patient accounts only. Staff please use the Clinic360 web portal."
                    });
                }

                string userId = _db.GetUserIdByEmail(email);

                if (string.IsNullOrWhiteSpace(userId))
                {
                    return Unauthorized(new { message = "User account could not be found." });
                }

                string fullName = _db.GetUserDisplayName(email);

                return CreateTokenResponse(userId, fullName, email, PatientRole);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Login failed unexpectedly.");
                return StatusCode(500, new { message = "An error occurred while processing login." });
            }
        }

        // POST: api/Auth/register
        [HttpPost("register")]
        public IActionResult Register([FromBody] RegisterRequest request)
        {
            try
            {
                string firstName = request.FirstName.Trim();
                string lastName = request.LastName.Trim();
                string email = request.Email.Trim().ToLowerInvariant();
                string phone = request.PhoneNumber.Trim();
                DateTime dob = request.DateOfBirth.Date;

                if (firstName.Length == 0 || lastName.Length == 0)
                {
                    return BadRequest(new { message = "Please enter your first name and surname." });
                }

                if (dob > Clinic360.Services.DatabaseService.ClinicToday)
                {
                    return BadRequest(new { message = "Date of birth cannot be in the future." });
                }

                if (dob < Clinic360.Services.DatabaseService.ClinicToday.AddYears(-120))
                {
                    return BadRequest(new { message = "Please enter a valid date of birth." });
                }

                // Same rules the Android app shows to the user.
                if (!IsStrongPassword(request.Password))
                {
                    return BadRequest(new
                    {
                        message = "Password must be at least 8 characters and include a number and a symbol."
                    });
                }

                bool registered = _db.RegisterPatientAccount(
                    firstName,
                    lastName,
                    email,
                    request.Password,
                    phone,
                    dob,
                    string.IsNullOrWhiteSpace(request.Allergies) ? "None" : request.Allergies.Trim(),
                    out string userId);

                if (!registered)
                {
                    return Conflict(new { message = "An account with this email address already exists." });
                }

                // Sign the new patient in straight away.
                return CreateTokenResponse(userId, $"{firstName} {lastName}", email, PatientRole);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Registration failed unexpectedly.");
                return StatusCode(500, new { message = "An error occurred while creating your account." });
            }
        }

        private static bool IsStrongPassword(string password) =>
            password.Length >= 8
            && password.Any(char.IsDigit)
            && password.Any(c => !char.IsLetterOrDigit(c));

        // Shared JWT creation for login and registration.
        private IActionResult CreateTokenResponse(string userId, string fullName, string email, string role)
        {
            var jwt = _configuration.GetSection("Jwt");

            string? secretKey = jwt["Key"];
            string? issuer = jwt["Issuer"];
            string? audience = jwt["Audience"];

            if (string.IsNullOrWhiteSpace(secretKey) ||
                string.IsNullOrWhiteSpace(issuer) ||
                string.IsNullOrWhiteSpace(audience))
            {
                _logger.LogError("JWT configuration is incomplete.");
                return StatusCode(500, new { message = "JWT configuration is incomplete." });
            }

            byte[] keyBytes = Encoding.UTF8.GetBytes(secretKey);

            if (keyBytes.Length < 32)
            {
                _logger.LogError("JWT signing key is shorter than 32 bytes.");
                return StatusCode(500, new { message = "JWT signing key must be at least 32 bytes." });
            }

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, userId),
                new Claim(ClaimTypes.Name, fullName),
                new Claim(ClaimTypes.Email, email),
                new Claim(ClaimTypes.Role, role)
            };

            var credentials = new SigningCredentials(
                new SymmetricSecurityKey(keyBytes),
                SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                notBefore: DateTime.UtcNow,
                expires: DateTime.UtcNow.AddHours(2),
                signingCredentials: credentials);

            return Ok(new LoginResponse
            {
                Token = new JwtSecurityTokenHandler().WriteToken(token),
                UserId = userId,
                FullName = fullName,
                Email = email,
                Role = role
            });
        }
    }
}
