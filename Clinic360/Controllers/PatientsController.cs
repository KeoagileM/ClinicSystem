using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class PatientsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
