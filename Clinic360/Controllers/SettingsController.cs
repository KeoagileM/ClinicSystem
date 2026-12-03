using Clinic360.Services;
using Clinic360.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Administrator")]
    [AutoValidateAntiforgeryToken]
    public class SettingsController : Controller
    {
        private static readonly string[] Tabs = { "profile", "hours", "security", "notifications" };
        private readonly DatabaseService _dbService;

        public SettingsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index() => View(Load());

        [HttpPost]
        public IActionResult Index(SettingsViewModel model, string activeTab)
        {
            var tab = Tabs.Contains(activeTab) ? activeTab : "profile";

            if (!TimeSpan.TryParse(model.OpenTime, out var open) || !TimeSpan.TryParse(model.CloseTime, out var close) || close <= open)
            {
                ModelState.AddModelError(nameof(model.CloseTime), "Closing time must be after opening time.");
                tab = "hours";
            }
            if (model.SessionTimeoutMinutes < 15 || model.SessionTimeoutMinutes > 1440)
            {
                ModelState.AddModelError(nameof(model.SessionTimeoutMinutes), "Session timeout must be between 15 and 1440 minutes.");
                tab = "security";
            }

            if (!ModelState.IsValid)
            {
                ViewBag.ActiveTab = tab;
                return View(model);
            }

            var before = ToDictionary(Load());
            var after = ToDictionary(model);
            var changed = after.Where(p => before[p.Key] != p.Value).Select(p => p.Key).ToList();

            if (changed.Count > 0)
            {
                _dbService.SaveSettings(after);
                _dbService.LogAuditByEmail(User.FindFirstValue(ClaimTypes.Email), "Settings Updated", "System", "Global",
                    "Changed: " + string.Join(", ", changed));
            }

            TempData["Success"] = changed.Count > 0 ? "Settings saved successfully." : "There was nothing to change.";
            TempData["ActiveTab"] = tab;
            return RedirectToAction("Index");
        }

        private SettingsViewModel Load()
        {
            var s = _dbService.GetSettings();
            var d = new SettingsViewModel(); // supplies the defaults

            return new SettingsViewModel
            {
                ClinicName = s.GetValueOrDefault("ClinicName", d.ClinicName),
                PracticeNumber = s.GetValueOrDefault("PracticeNumber", d.PracticeNumber),
                PhoneNumber = s.GetValueOrDefault("PhoneNumber", d.PhoneNumber),
                EmailAddress = s.GetValueOrDefault("EmailAddress", d.EmailAddress),
                Address = s.GetValueOrDefault("Address", d.Address),
                OpenTime = s.GetValueOrDefault("OpenTime", d.OpenTime),
                CloseTime = s.GetValueOrDefault("CloseTime", d.CloseTime),
                OperatingDays = s.GetValueOrDefault("OperatingDays", d.OperatingDays),
                Require2FA = bool.TryParse(s.GetValueOrDefault("Require2FA"), out var twoFactor) ? twoFactor : d.Require2FA,
                SessionTimeoutMinutes = int.TryParse(s.GetValueOrDefault("SessionTimeoutMinutes"), out var minutes) ? minutes : d.SessionTimeoutMinutes,
                EmailNotifications = bool.TryParse(s.GetValueOrDefault("EmailNotifications"), out var email) ? email : d.EmailNotifications,
                SmsNotifications = bool.TryParse(s.GetValueOrDefault("SmsNotifications"), out var sms) ? sms : d.SmsNotifications
            };
        }

        private static Dictionary<string, string> ToDictionary(SettingsViewModel m) => new()
        {
            { "ClinicName", Clean(m.ClinicName) },
            { "PracticeNumber", Clean(m.PracticeNumber) },
            { "PhoneNumber", Clean(m.PhoneNumber) },
            { "EmailAddress", Clean(m.EmailAddress) },
            { "Address", Clean(m.Address) },
            { "OpenTime", Clean(m.OpenTime) },
            { "CloseTime", Clean(m.CloseTime) },
            { "OperatingDays", Clean(m.OperatingDays) },
            { "Require2FA", m.Require2FA.ToString().ToLower() },
            { "SessionTimeoutMinutes", m.SessionTimeoutMinutes.ToString() },
            { "EmailNotifications", m.EmailNotifications.ToString().ToLower() },
            { "SmsNotifications", m.SmsNotifications.ToString().ToLower() }
        };

        private static string Clean(string? value) => (value ?? "").Trim().Replace("\r\n", "\n");
    }
}