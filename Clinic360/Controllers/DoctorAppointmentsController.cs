using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class DoctorAppointmentsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
