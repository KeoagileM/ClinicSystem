using Clinic360.Services;
using Clinic360.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Administrator")]
    public class SettingsController : Controller
    {
        private readonly DatabaseService _dbService;

        public SettingsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index()
        {
            var s = _dbService.GetSettings(); // Dictionary<string, string>

            // Map Dictionary to ViewModel (with fallbacks if not set yet)
            var model = new SettingsViewModel
            {
                ClinicName = s.GetValueOrDefault("ClinicName", "Greenway Clinic"),
                PracticeNumber = s.GetValueOrDefault("PracticeNumber", "PR-2026-0148"),
                PhoneNumber = s.GetValueOrDefault("PhoneNumber", "+27 11 555 0180"),
                EmailAddress = s.GetValueOrDefault("EmailAddress", "hello@greenwayclinic.co.za"),
                Address = s.GetValueOrDefault("Address", "18 Greenway Road, Johannesburg, 2193"),

                OpenTime = s.GetValueOrDefault("OpenTime", "08:00"),
                CloseTime = s.GetValueOrDefault("CloseTime", "17:00"),
                OperatingDays = s.GetValueOrDefault("OperatingDays", "Monday - Friday"),

                Require2FA = bool.Parse(s.GetValueOrDefault("Require2FA", "false")),
                SessionTimeoutMinutes = int.Parse(s.GetValueOrDefault("SessionTimeoutMinutes", "120")),

                EmailNotifications = bool.Parse(s.GetValueOrDefault("EmailNotifications", "true")),
                SmsNotifications = bool.Parse(s.GetValueOrDefault("SmsNotifications", "false")),
            };

            return View(model);
        }

        [HttpPost]
        public IActionResult Index(SettingsViewModel model)
        {
            var settingsDict = new Dictionary<string, string>
            {
                { "ClinicName", model.ClinicName },
                { "PracticeNumber", model.PracticeNumber },
                { "PhoneNumber", model.PhoneNumber },
                { "EmailAddress", model.EmailAddress },
                { "Address", model.Address },

                { "OpenTime", model.OpenTime },
                { "CloseTime", model.CloseTime },
                { "OperatingDays", model.OperatingDays },

                { "Require2FA", model.Require2FA.ToString().ToLower() },
                { "SessionTimeoutMinutes", model.SessionTimeoutMinutes.ToString() },

                { "EmailNotifications", model.EmailNotifications.ToString().ToLower() },
                { "SmsNotifications", model.SmsNotifications.ToString().ToLower() }
            };

            _dbService.SaveSettings(settingsDict);

            var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "";
            _dbService.LogAudit(userId, "Updated Settings", "System", "Global");

            ViewBag.Success = "Settings saved successfully.";
            ViewBag.ActiveTab = Request.Form["ActiveTab"].ToString() ?? "profile";

            return View(model);
        }
    }
}