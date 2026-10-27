using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class StaffController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
