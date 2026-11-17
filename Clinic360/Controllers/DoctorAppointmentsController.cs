using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Administrator, Receptionist, Doctor")] // Allow these roles
    public class DoctorAppointmentsController : Controller
    {
        private readonly DatabaseService _dbService;

        public DoctorAppointmentsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index()
        {
            var appointments = _dbService.GetAppointments();
            return View(appointments);
        }
    }
}