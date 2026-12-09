using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Clinic360.Services
{
    /// <summary>
    /// On startup (in the background, so the site opens immediately) looks for the newest
    /// "Data/*Medicine*Prices*.xlsx" and imports it when the table is empty or the file is new.
    /// To update the list: drop the newer government file into Data/ and restart the app.
    /// </summary>
    public class MedicationImportService : BackgroundService
    {
        private readonly DatabaseService _db;
        private readonly IWebHostEnvironment _env;
        private readonly ILogger<MedicationImportService> _log;

        public MedicationImportService(DatabaseService db, IWebHostEnvironment env, ILogger<MedicationImportService> log)
        {
            _db = db;
            _env = env;
            _log = log;
        }

        protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.Run(() =>
        {
            try
            {
                var dir = Path.Combine(_env.ContentRootPath, "Data");
                if (!Directory.Exists(dir))
                {
                    _log.LogInformation("Medication list: folder '{Dir}' not found. Autocomplete stays off until a price list is added.", dir);
                    return;
                }

                var file = Directory.GetFiles(dir, "*Medicine*Prices*.xlsx")
                                    .Where(f => !Path.GetFileName(f).StartsWith("~$"))   // ignore Excel lock files
                                    .OrderByDescending(File.GetLastWriteTimeUtc)
                                    .FirstOrDefault();
                if (file == null)
                {
                    _log.LogInformation("Medication list: no '*Medicine*Prices*.xlsx' file in '{Dir}'.", dir);
                    return;
                }

                if (!_db.MedicationListNeedsImport(file))
                {
                    _log.LogInformation("Medication list is up to date ({File}).", Path.GetFileName(file));
                    return;
                }

                _log.LogInformation("Importing medication list from {File} ...", Path.GetFileName(file));
                var r = _db.ImportMedicationsFromExcel(file);
                _log.LogInformation(
                    "Medication list imported: {Imported} products ({Active} active), {Skipped} rows skipped (no NAPPI code), {Dupes} duplicates ignored, prices effective {Date:d MMMM yyyy}.",
                    r.Imported, r.Active, r.SkippedNoNappi, r.DuplicatesIgnored, r.EffectiveDate);
            }
            catch (Exception ex)
            {
                // Never take the site down because of the optional medication list.
                _log.LogError(ex, "Medication list import failed. Prescriptions can still be typed manually.");
            }
        }, stoppingToken);
    }
}