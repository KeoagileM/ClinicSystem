using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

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
            // Get today's appointments using the method we created earlier
            var todayAppointments = _dbService.GetAppointmentsByDate(DateTime.Today);

            return View(todayAppointments);
        }
    }
}