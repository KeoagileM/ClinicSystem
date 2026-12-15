using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Administrator")]
    [AutoValidateAntiforgeryToken]
    public class StaffController : Controller
    {
        private static readonly string[] StaffRoles = { "Doctor", "Receptionist", "Administrator" };
        private readonly DatabaseService _dbService;

        public StaffController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index(bool includePatients = false, bool add = false)
        {
            ViewBag.IncludePatients = includePatients;
            ViewBag.OpenAdd = add;
            ViewBag.CurrentEmail = CurrentEmail;

            var users = _dbService.GetStaff()
                .Where(u => includePatients || u.Role != "Patient")
                .ToList();
            return View(users);
        }

        [HttpPost]
        public IActionResult Create(string firstName, string lastName, string email, string phone, string role)
        {
            firstName = firstName?.Trim() ?? "";
            lastName = lastName?.Trim() ?? "";
            email = email?.Trim() ?? "";
            phone = phone?.Trim() ?? "";

            if (firstName.Length == 0 || lastName.Length == 0 || firstName.Length > 100 || lastName.Length > 100
                || email.Length > 256 || !new EmailAddressAttribute().IsValid(email)
                || phone.Length > 20 || !StaffRoles.Contains(role))
            {
                TempData["Error"] = "Please check the staff details and try again.";
                return RedirectToAction("Index", new { add = true });
            }

            var password = PasswordHelper.GenerateTemporaryPassword();
            if (!_dbService.RegisterUser(email, password, role, firstName, lastName, phone))
            {
                TempData["Error"] = "A user with this email address already exists.";
                return RedirectToAction("Index", new { add = true });
            }

            _dbService.LogAuditByEmail(CurrentEmail, "Staff Account Created", "User", email, $"{firstName} {lastName} ({role})");
            TempData["Success"] = $"{firstName} {lastName} was added.";
            TempData["TempPassword"] = password;
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult ToggleStatus(string id, bool isActive, bool includePatients = false)
        {
            var users = _dbService.GetStaff();
            var target = users.FirstOrDefault(u => u.Id == id);

            if (target == null)
                TempData["Error"] = "That account could not be found.";
            else if (!isActive && string.Equals(target.Email, CurrentEmail, StringComparison.OrdinalIgnoreCase))
                TempData["Error"] = "You cannot deactivate your own account.";
            else if (!isActive && target.Role == "Administrator"
                     && !users.Any(u => u.Id != id && u.Role == "Administrator" && u.IsActive))
                TempData["Error"] = "You cannot deactivate the last active administrator.";
            else
            {
                _dbService.ToggleUserStatus(id, isActive);
                _dbService.LogAuditByEmail(CurrentEmail, isActive ? "Staff Activated" : "Staff Deactivated", "User",
                    target.Email, $"{target.FullName} ({target.Role})");
                TempData["Success"] = $"{target.FullName} is now {(isActive ? "active" : "inactive")}.";
            }

            return RedirectToAction("Index", new { includePatients });
        }

        public IActionResult Export(bool includePatients = false)
        {
            var users = _dbService.GetStaff().Where(u => includePatients || u.Role != "Patient").ToList();
            var rows = new List<string[]> { new[] { "Name", "Role", "Email", "Phone", "Status" } };
            rows.AddRange(users.Select(u => new[]
            {
                u.FullName, u.Role, u.Email, u.PhoneNumber, u.IsActive ? "Active" : "Inactive"
            }));

            _dbService.LogAuditByEmail(CurrentEmail, "Staff List Exported", "Report", "CSV", $"{users.Count} account(s)");
            return File(CsvExport.Build(rows), "text/csv", $"Staff_{Clinic360.Services.DatabaseService.ClinicNow:yyyyMMdd}.csv");
        }

        private string CurrentEmail => User.FindFirstValue(ClaimTypes.Email) ?? "";
    }
}
