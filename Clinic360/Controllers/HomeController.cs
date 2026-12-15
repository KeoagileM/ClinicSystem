using Clinic360.Services;
using Clinic360.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Administrator")]
    public class HomeController : Controller
    {
        private readonly DatabaseService _dbService;

        public HomeController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index()
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";
            var today = new AuditFilter { From = Clinic360.Services.DatabaseService.ClinicToday, To = Clinic360.Services.DatabaseService.ClinicToday };
            var failed = new AuditFilter { From = Clinic360.Services.DatabaseService.ClinicToday, To = Clinic360.Services.DatabaseService.ClinicToday, ActionName = "Failed Sign-in" };

            ViewBag.AdminName = _dbService.GetUserDisplayName(email);
            ViewBag.EventsToday = _dbService.SearchAuditLogs(today, 1, 1).Total;
            ViewBag.FailedToday = _dbService.SearchAuditLogs(failed, 1, 1).Total;

            return View(_dbService.GetAdminDashboardData());
        }
    }
}
