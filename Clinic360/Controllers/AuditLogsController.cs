using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class AuditLogsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
