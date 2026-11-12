using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class NotificationsController : Controller
    {
        public IActionResult Index() => View();
    }
}