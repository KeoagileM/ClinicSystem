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
            // Fetch all appointments from the database
            var appointments = _dbService.GetAppointments();

            // Pass them to the view
            return View(appointments);

        }
    }
}