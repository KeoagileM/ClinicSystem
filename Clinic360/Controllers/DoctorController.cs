using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Web.Controllers
{
    public class DoctorController : Controller
    {
        public IActionResult Overview()
        {
            return View();
        }

        public IActionResult Appointments()
        {
            return View();
        }

        public IActionResult ClinicalRecords()
        {
            return View();
        }
    }
}