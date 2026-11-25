using Clinic360.Services;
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
            var name = email.Split('@')[0];
            ViewBag.AdminName = char.ToUpper(name[0]) + name.Substring(1);

            var model = _dbService.GetAdminDashboardData();
            return View(model);
        }
    }
}