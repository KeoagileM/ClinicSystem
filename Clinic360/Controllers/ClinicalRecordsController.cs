using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class ClinicalRecordsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
