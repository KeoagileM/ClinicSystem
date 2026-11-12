using System.Diagnostics;
using Clinic360.Models;
using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    public class HomeController : Controller
    {
        //APIs will be called here to get the data
        // var dashboardData = await _apiService.GetDashboardDataAsync();
        // return View(dashboardData);

        // The Admin Dashboard (what we already built)
        public IActionResult Index()
        {
            return View();
        }

        // The NEW Doctor Dashboard
        public IActionResult DoctorDashboard()
        {
            return View();
        }

    }
}
