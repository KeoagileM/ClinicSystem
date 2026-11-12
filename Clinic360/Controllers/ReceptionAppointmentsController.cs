using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class ReceptionAppointmentsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
