using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class SettingsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
