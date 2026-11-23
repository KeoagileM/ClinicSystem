using Clinic360.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    public class AccountController : Controller
    {
        private readonly DatabaseService _dbService;

        public AccountController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        [HttpGet]
        public IActionResult Login()
        {
            // If already logged in, redirect to their dashboard
            if (User.Identity != null && User.Identity.IsAuthenticated)
            {
                var role = User.FindFirst(ClaimTypes.Role)?.Value;
                return RedirectBasedOnRole(role);
            }
            return View();
        }

        [HttpPost]
        [HttpPost]
        public async Task<IActionResult> Login(string email, string password)
        {
            // ... (existing validation code)

            var role = _dbService.Login(email, password);

            if (role == null)
            {
                ViewBag.Error = "Invalid email or password.";
                return View();
            }

            // Get the actual UserId from the database
            var userId = _dbService.GetUserIdByEmail(email);

            // Create user claims (identity) to store in the secure cookie
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, userId), // <-- ADD THIS LINE
                new Claim(ClaimTypes.Name, email),
                new Claim(ClaimTypes.Email, email),
                new Claim(ClaimTypes.Role, role)
            };

            var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(claimsIdentity));

            return RedirectBasedOnRole(role);
        }

        [HttpGet]
        public IActionResult Register() => View();

        [HttpPost]
        public IActionResult Register(string fullName, string email, string password, string accountType, string phone)
        {
            if (string.IsNullOrEmpty(fullName) || string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            {
                ViewBag.Error = "All required fields must be filled.";
                return View();
            }

            // Split full name into first and last name
            var nameParts = fullName.Trim().Split(' ', 2);
            var firstName = nameParts[0];
            var lastName = nameParts.Length > 1 ? nameParts[1] : "";

            // Register the user in the database
            var success = _dbService.RegisterUser(email, password, accountType, firstName, lastName, phone);

            if (!success)
            {
                ViewBag.Error = "An account with this email already exists.";
                return View();
            }

            ViewBag.Success = "Account created successfully. You can now sign in.";
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Logout()
        {
            // Clear the authentication cookie
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Login");
        }

        private IActionResult RedirectBasedOnRole(string? role)
        {
            return role switch
            {
                "Administrator" => RedirectToAction("Index", "Home"),
                "Doctor" => RedirectToAction("Overview", "Doctor"),
                "Receptionist" => RedirectToAction("Overview", "Reception"),
                "Patient" => RedirectToAction("Index", "Home"), // Update if you build a Patient dashboard later
                _ => RedirectToAction("Index", "Home")
            };
        }
    }
}