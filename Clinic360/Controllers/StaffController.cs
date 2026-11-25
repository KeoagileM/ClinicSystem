using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Administrator")]
    public class StaffController : Controller
    {
        private readonly DatabaseService _dbService;

        public StaffController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index()
        {
            var staff = _dbService.GetStaff();
            return View(staff);
        }

        [HttpPost]
        public IActionResult ToggleStatus(string id, bool isActive)
        {
            _dbService.ToggleUserStatus(id, isActive);

            // Log the action
            var adminId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "";
            _dbService.LogAudit(adminId, isActive ? "Activated Staff" : "Deactivated Staff", "User", id);

            return RedirectToAction("Index");
        }
    }
}