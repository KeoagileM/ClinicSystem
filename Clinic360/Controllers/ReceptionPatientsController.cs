using Clinic360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.RegularExpressions;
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

        private const int PageSize = 10;

        public IActionResult Index(string? searchString, int pageNumber = 1, bool register = false)
        {
            var patients = _dbService.GetPatients(searchString);
            var totalPages = Math.Max(1, (int)Math.Ceiling(patients.Count / (double)PageSize));
            pageNumber = Math.Clamp(pageNumber, 1, totalPages);

            ViewBag.CurrentFilter = searchString;
            ViewBag.TotalRecords = patients.Count;
            ViewBag.PageNumber = pageNumber;
            ViewBag.TotalPages = totalPages;
            ViewBag.OpenRegister = register;

            return View(patients.Skip((pageNumber - 1) * PageSize).Take(PageSize).ToList());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Register(string firstName, string lastName, string email, string phone, DateTime dob, string allergies)
        {
            firstName = firstName?.Trim() ?? "";
            lastName = lastName?.Trim() ?? "";
            email = email?.Trim() ?? "";
            phone = phone?.Trim() ?? "";
            allergies = allergies?.Trim() ?? "";

            string? error = null;
            if (firstName.Length == 0 || lastName.Length == 0 || firstName.Length > 100 || lastName.Length > 100)
                error = "First and last name are required (up to 100 characters each).";
            else if (email.Length > 256 || !new EmailAddressAttribute().IsValid(email))
                error = "Please enter a valid email address.";
            else if (phone.Length > 0 && !Regex.IsMatch(phone, @"^[0-9+() \-]{7,20}$"))
                error = "Please enter a valid phone number.";
            else if (dob > Clinic360.Services.DatabaseService.ClinicToday || dob < Clinic360.Services.DatabaseService.ClinicToday.AddYears(-120))
                error = "Please enter a valid date of birth.";
            else if (allergies.Length > 500)
                error = "Allergies may be up to 500 characters.";
            else if (_dbService.EmailExists(email))
                error = "A user with this email address already exists.";

            if (error != null)
            {
                TempData["Error"] = error;
                return RedirectToAction("Index", new { register = true });
            }

            var tempPassword = _dbService.RegisterPatient(firstName, lastName, email, phone, dob, allergies);

            _dbService.LogAuditByEmail(User.FindFirstValue(ClaimTypes.Email), "Patient Registered", "Patient", email,
                $"{firstName} {lastName}");

            TempData["Success"] = $"{firstName} {lastName} was registered.";
            TempData["TempPassword"] = tempPassword;
            return RedirectToAction("Index");
        }

        [HttpGet]
        public IActionResult GetPatientHistory(int id)
        {
            var patient = _dbService.GetPatients().FirstOrDefault(p => p.PatientId == id);
            if (patient == null) return NotFound();

            patient.Appointments = _dbService.GetAppointmentsByPatientId(id);
            return PartialView("_PatientHistoryModal", patient);
        }

        [HttpGet]
        public IActionResult ExportPdf(string? searchString)
        {
            // Exports what the receptionist is currently searching for
            var patients = _dbService.GetPatients(searchString);

            _dbService.LogAuditByEmail(User.FindFirstValue(ClaimTypes.Email), "Patient Directory Exported", "Report", "PDF",
                $"{patients.Count} patient(s)");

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
            return File(pdfBytes, "application/pdf", $"Patients_Export_{Clinic360.Services.DatabaseService.ClinicNow:yyyyMMdd}.pdf");
        }

        private void ComposeHeader(IContainer container)
        {
            container.Row(row =>
            {
                row.RelativeItem().Column(column =>
                {
                    column.Item().Text("Clinic360 Patient Directory").FontSize(20).SemiBold().FontColor(Colors.Blue.Darken2);
                    column.Item().Text($"Generated on {Clinic360.Services.DatabaseService.ClinicNow:dd MMMM yyyy} at {Clinic360.Services.DatabaseService.ClinicNow:HH:mm}").FontSize(10).FontColor(Colors.Grey.Medium);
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
                    columns.RelativeColumn(1.8f); // DOB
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
