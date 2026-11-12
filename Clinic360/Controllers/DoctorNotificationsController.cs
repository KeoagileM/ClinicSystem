using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class DoctorNotificationsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
