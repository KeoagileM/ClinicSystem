using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Administrator")]
    public class NotificationsController : Controller
    {
        public IActionResult Index() => View();
    }
}