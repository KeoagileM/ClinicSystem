using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Clinic360.Controllers
{
    [Authorize(Roles = "Receptionist")]
    public class ReceptionPatientsController : Controller
    {
        private readonly DatabaseService _dbService;

        public ReceptionPatientsController(DatabaseService dbService)
        {
            _dbService = dbService;
        }

        public IActionResult Index(string searchString)
        {
            // Pass the search string to the database method
            var patients = _dbService.GetPatients(searchString);

            // Keep the search text in the view so the user doesn't lose it on page reload
            ViewBag.CurrentFilter = searchString;

            return View(patients);
        }

        [HttpPost]
        public IActionResult Register(string firstName, string lastName, string email, string phone, DateTime dob, string allergies)
        {
            if (!string.IsNullOrEmpty(email))
            {
                _dbService.RegisterPatient(firstName, lastName, email, phone, dob, allergies);
            }
            return RedirectToAction("Index");
        }

        [HttpGet]
        public IActionResult GetPatientHistory(int id)
        {
            var patients = _dbService.GetPatients();
            var patient = patients.FirstOrDefault(p => p.PatientId == id);

            if (patient == null) return NotFound();

            patient.Appointments = _dbService.GetAppointmentsByPatientId(id);
            return PartialView("_PatientHistoryModal", patient);
        }

        // NEW: Export PDF Action
        [HttpGet]
        public IActionResult ExportPdf()
        {
            var patients = _dbService.GetPatients();

            // QuestPDF Setup
            QuestPDF.Settings.License = LicenseType.Community;

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(2, Unit.Centimetre);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(11).FontFamily(Fonts.Lato));

                    page.Header().Element(ComposeHeader);
                    page.Content().Element(x => ComposeContent(x, patients));
                    page.Footer().AlignCenter().Text(x =>
                    {
                        x.CurrentPageNumber();
                        x.Span(" / ");
                        x.TotalPages();
                    });
                });
            });

            var pdfBytes = document.GeneratePdf();
            return File(pdfBytes, "application/pdf", $"Patients_Export_{DateTime.Now:yyyyMMdd}.pdf");
        }

        private void ComposeHeader(IContainer container)
        {
            container.Row(row =>
            {
                row.RelativeItem().Column(column =>
                {
                    column.Item().Text("Clinic360 Patient Directory").FontSize(20).SemiBold().FontColor(Colors.Blue.Darken2);
                    column.Item().Text($"Generated on {DateTime.Now:dd MMMM yyyy} at {DateTime.Now:HH:mm}").FontSize(10).FontColor(Colors.Grey.Medium);
                });
            });
        }

        private void ComposeContent(IContainer container, List<Clinic360.ViewModels.PatientViewModel> patients)
        {
            container.PaddingVertical(1, Unit.Centimetre).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(40);  // Number
                    columns.RelativeColumn(2);   // Name
                    columns.RelativeColumn(2);   // Patient No.
                    columns.RelativeColumn(3);   // Email
                    columns.RelativeColumn(1.5f); // DOB
                });

                // Header
                table.Header(header =>
                {
                    header.Cell().Element(CellStyle).Text("#").SemiBold();
                    header.Cell().Element(CellStyle).Text("Patient Name").SemiBold();
                    header.Cell().Element(CellStyle).Text("Patient No.").SemiBold();
                    header.Cell().Element(CellStyle).Text("Contact Email").SemiBold();
                    header.Cell().Element(CellStyle).Text("Date of Birth").SemiBold();

                    static IContainer CellStyle(IContainer container)
                    {
                        return container.DefaultTextStyle(x => x.SemiBold()).PaddingVertical(5).BorderBottom(1).BorderColor(Colors.Black);
                    }
                });

                // Rows
                int index = 1;
                foreach (var patient in patients)
                {
                    table.Cell().Element(CellStyle).Text(index.ToString());
                    table.Cell().Element(CellStyle).Text(patient.FullName);
                    table.Cell().Element(CellStyle).Text(patient.PatientNumber);
                    table.Cell().Element(CellStyle).Text(patient.Email);
                    table.Cell().Element(CellStyle).Text(patient.DateOfBirth);

                    static IContainer CellStyle(IContainer container)
                    {
                        return container.PaddingVertical(5).BorderBottom(1).BorderColor(Colors.Grey.Lighten2);
                    }
                    index++;
                }
            });
        }
    }
}