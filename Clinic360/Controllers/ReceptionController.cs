using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class ReceptionController : Controller
    {
        public IActionResult Overview() => View();
    }
}