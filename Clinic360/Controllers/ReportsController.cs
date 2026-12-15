using Clinic360.Services;
using Clinic360.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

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
            => View(BuildReport(startDate, endDate));

        public IActionResult Export(DateTime? startDate, DateTime? endDate)
        {
            var report = BuildReport(startDate, endDate);
            var period = $"{report.StartDate:yyyy-MM-dd} to {report.EndDate:yyyy-MM-dd}";

            var rows = new List<string[]>
            {
                new[] { "Clinic360 report", period },
                new[] { "Total appointments", report.TotalAppointments.ToString() },
                new[] { "Completed", report.CompletedAppointments.ToString() },
                new[] { "Cancelled", report.CancelledAppointments.ToString() },
                new[] { "No show", report.NoShowAppointments.ToString() },
                new[] { "" },
                new[] { "Day", "Appointments" }
            };
            rows.AddRange(report.DailyLabels.Select((label, i) => new[]
            {
                report.StartDate.AddDays(i).ToString("yyyy-MM-dd"), report.DailyData[i].ToString()
            }));
            rows.Add(new[] { "" });
            rows.Add(new[] { "Doctor", "Completed appointments" });
            rows.AddRange(report.Workloads.Select(w => new[] { w.DoctorName, w.Count.ToString() }));

            _dbService.LogAuditByEmail(User.FindFirstValue(ClaimTypes.Email), "Report Exported", "Report", "CSV", period);
            return File(CsvExport.Build(rows), "text/csv", $"Report_{report.StartDate:yyyyMMdd}_{report.EndDate:yyyyMMdd}.csv");
        }

        private ReportsViewModel BuildReport(DateTime? startDate, DateTime? endDate)
        {
            // Defaults to the last 7 days; keeps odd or huge ranges within sensible limits
            var end = (endDate ?? Clinic360.Services.DatabaseService.ClinicToday).Date;
            if (end.Year < 2000 || end.Year > 2100) end = Clinic360.Services.DatabaseService.ClinicToday;

            var start = (startDate ?? end.AddDays(-6)).Date;
            if (start > end) start = end;
            if ((end - start).TotalDays > 365) start = end.AddDays(-365);

            var daily = _dbService.GetAppointmentsByDateRange(start, end, out List<string> labels);
            var outcomes = _dbService.GetAppointmentOutcomes(start, end);

            return new ReportsViewModel
            {
                StartDate = start,
                EndDate = end,
                DailyLabels = labels,
                DailyData = daily,
                TotalAppointments = outcomes.Total,
                CompletedAppointments = outcomes.Completed,
                CancelledAppointments = outcomes.Cancelled,
                NoShowAppointments = outcomes.NoShow,
                Workloads = _dbService.GetDoctorWorkloads(start, end)
            };
        }
    }
}
