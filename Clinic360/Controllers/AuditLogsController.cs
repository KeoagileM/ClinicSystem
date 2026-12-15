using Clinic360.Services;
using Clinic360.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Administrator")]
    public class AuditLogsController : Controller
    {
        private const int PageSize = 20;
        private readonly DatabaseService _dbService;

        public AuditLogsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index([FromQuery] AuditFilter filter, int pageNumber = 1)
        {
            pageNumber = Math.Clamp(pageNumber, 1, 100000);
            var result = _dbService.SearchAuditLogs(filter, pageNumber, PageSize);
            var totalPages = Math.Max(1, (int)Math.Ceiling(result.Total / (double)PageSize));

            if (pageNumber > totalPages)
            {
                pageNumber = totalPages;
                result = _dbService.SearchAuditLogs(filter, pageNumber, PageSize);
            }

            return View(new AuditPageViewModel
            {
                Filter = filter,
                Items = result.Items,
                Total = result.Total,
                PageNumber = pageNumber,
                TotalPages = totalPages,
                Actors = _dbService.GetAuditActors(),
                Actions = _dbService.GetAuditActions(),
                EntityTypes = _dbService.GetAuditEntityTypes()
            });
        }

        public IActionResult Export([FromQuery] AuditFilter filter)
        {
            var items = _dbService.SearchAuditLogs(filter, 1, 0).Items;
            var rows = new List<string[]> { new[] { "Timestamp", "Actor", "Action", "Entity", "Entity ID", "Details" } };
            rows.AddRange(items.Select(i => new[]
            {
                i.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"), i.UserName, i.Action, i.EntityType, i.EntityId, i.Details
            }));

            _dbService.LogAuditByEmail(User.FindFirstValue(ClaimTypes.Email), "Audit Log Exported", "Report", "CSV",
                $"{items.Count} event(s)");

            return File(CsvExport.Build(rows), "text/csv", $"AuditLog_{Clinic360.Services.DatabaseService.ClinicNow:yyyyMMdd_HHmm}.csv");
        }
    }
}
