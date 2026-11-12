using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Web.Controllers
{
    public class DoctorController : Controller
    {
        public IActionResult Overview()
        {
            return View();
        }

    }
}