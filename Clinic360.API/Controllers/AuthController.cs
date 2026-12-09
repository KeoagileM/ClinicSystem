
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
        private readonly DatabaseService _db;
        private readonly IConfiguration _configuration;

        public AuthController(
            DatabaseService db,
            IConfiguration configuration)
        {
            _db = db;
            _configuration = configuration;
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
                    return Unauthorized(new
                    {
                        message = "Invalid email or password."
                    });
                }

                string userId = _db.GetUserIdByEmail(email);

                if (string.IsNullOrWhiteSpace(userId))
                {
                    return Unauthorized(new
                    {
                        message = "User account could not be found."
                    });
                }

                string fullName = _db.GetUserDisplayName(email);

                return CreateTokenResponse(
                    userId,
                    fullName,
                    email,
                    role);
            }
            catch
            {
                return StatusCode(500, new
                {
                    message = "An error occurred while processing login."
                });
            }
        }

        // POST: api/Auth/register
        [HttpPost("register")]
        public IActionResult Register([FromBody] RegisterRequest request)
        {
            try
            {
                string email = request.Email.Trim().ToLowerInvariant();

                DateTime dob = request.DateOfBirth!.Date;

                if (dob.Date > DateTime.Today)
                {
                    return BadRequest(new
                    {
                        message = "Date of birth cannot be in the future."
                    });
                }

                if (string.IsNullOrWhiteSpace(request.FirstName) ||
                    string.IsNullOrWhiteSpace(request.LastName) ||
                    string.IsNullOrWhiteSpace(email) ||
                    string.IsNullOrWhiteSpace(request.Password))
                {
                    return BadRequest(new
                    {
                        message = "Please complete all required fields."
                    });
                }

                bool registered = _db.RegisterPatientAccount(
                    request.FirstName,
                    request.LastName,
                    email,
                    request.Password,
                    request.PhoneNumber ?? string.Empty,
                    dob,
                    request.Allergies ?? "None",
                    out string userId);

                if (!registered)
                {
                    return Conflict(new
                    {
                        message = "An account with this email address already exists."
                    });
                }

                string fullName =
                    $"{request.FirstName.Trim()} {request.LastName.Trim()}";

                // Automatically sign in the newly registered patient.
                return CreateTokenResponse(
                    userId,
                    fullName,
                    email,
                    "Patient");
            }
            catch
            {
                return StatusCode(500, new
                {
                    message = "An error occurred while creating your account."
                });
            }
        }

        // Shared JWT creation for login and registration.
        private IActionResult CreateTokenResponse(
            string userId,
            string fullName,
            string email,
            string role)
        {
            var jwt = _configuration.GetSection("Jwt");

            string? secretKey = jwt["Key"];
            string? issuer = jwt["Issuer"];
            string? audience = jwt["Audience"];

            if (string.IsNullOrWhiteSpace(secretKey) ||
                string.IsNullOrWhiteSpace(issuer) ||
                string.IsNullOrWhiteSpace(audience))
            {
                return StatusCode(500, new
                {
                    message = "JWT configuration is incomplete."
                });
            }

            byte[] keyBytes = Encoding.UTF8.GetBytes(secretKey);

            if (keyBytes.Length < 32)
            {
                return StatusCode(500, new
                {
                    message = "JWT signing key must be at least 32 bytes."
                });
            }

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, userId),
                new Claim(ClaimTypes.Name, fullName),
                new Claim(ClaimTypes.Email, email),
                new Claim(ClaimTypes.Role, role)
            };

            var signingKey = new SymmetricSecurityKey(keyBytes);

            var credentials = new SigningCredentials(
                signingKey,
                SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                notBefore: DateTime.UtcNow,
                expires: DateTime.UtcNow.AddHours(2),
                signingCredentials: credentials);

            string tokenString =
                new JwtSecurityTokenHandler().WriteToken(token);

            var response = new LoginResponse
            {
                Token = tokenString,
                UserId = userId,
                FullName = fullName,
                Email = email,
                Role = role
            };

            return Ok(response);
        }
    }
}