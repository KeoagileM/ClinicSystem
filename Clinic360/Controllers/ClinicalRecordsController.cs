using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Doctor")]
    public class ClinicalRecordsController : Controller
    {
        public IActionResult Index() => View();
    }
}