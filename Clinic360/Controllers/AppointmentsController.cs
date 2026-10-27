using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class AppointmentsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
