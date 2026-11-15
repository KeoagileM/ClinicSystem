using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Administrator, Receptionist")]
    public class PatientsController : Controller
    {
        public IActionResult Index() => View();
    }
}