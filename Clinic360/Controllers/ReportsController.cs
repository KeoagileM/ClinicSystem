using Clinic360.Services;
using Clinic360.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Administrator")]
    public class ReportsController : Controller
    {
        private readonly DatabaseService _dbService;

        public ReportsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index(DateTime? startDate, DateTime? endDate)
        {
            // Default to the last 7 days if no dates are provided
            var start = startDate ?? DateTime.Today.AddDays(-6);
            var end = endDate ?? DateTime.Today;

            // Ensure end date is always >= start date
            if (end < start) end = start;

            var dailyData = _dbService.GetAppointmentsByDateRange(start, end, out List<string> labels);
            var outcomes = _dbService.GetAppointmentOutcomes(start, end);
            var workloads = _dbService.GetDoctorWorkloads(start, end);

            var model = new ReportsViewModel
            {
                StartDate = start,
                EndDate = end,
                DailyLabels = labels,
                DailyData = dailyData,
                TotalAppointments = outcomes.Total,
                CompletedAppointments = outcomes.Completed,
                CancelledAppointments = outcomes.Cancelled,
                NoShowAppointments = outcomes.NoShow,
                Workloads = workloads
            };

            return View(model);
        }
    }
}