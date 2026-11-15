using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Doctor")]
    public class DoctorNotificationsController : Controller
    {
        public IActionResult Index() => View();
    }
}