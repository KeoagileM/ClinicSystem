using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Receptionist")]
    public class ReceptionPatientsController : Controller
    {
        public IActionResult Index() => View();
    }
}