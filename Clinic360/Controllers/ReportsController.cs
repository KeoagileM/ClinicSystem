using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class ReportsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
