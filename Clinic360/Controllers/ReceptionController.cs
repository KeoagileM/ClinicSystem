using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Receptionist")]
    public class ReceptionController : Controller
    {
        private readonly DatabaseService _dbService;

        public ReceptionController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Overview()
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";
            var hour = Clinic360.Services.DatabaseService.ClinicNow.Hour;

            ViewBag.UserName = _dbService.GetUserDisplayName(email);
            ViewBag.Greeting = hour < 12 ? "Good morning" : hour < 18 ? "Good afternoon" : "Good evening";
            ViewBag.NewPatients = _dbService.CountPatientsRegisteredOn(Clinic360.Services.DatabaseService.ClinicToday);

            return View(_dbService.GetAppointmentsByDate(Clinic360.Services.DatabaseService.ClinicToday));
        }
    }
}
