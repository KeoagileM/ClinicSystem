using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class ReceptionPatientsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
