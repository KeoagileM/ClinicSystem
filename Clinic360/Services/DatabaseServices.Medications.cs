using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Clinic360.ViewModels;
using Microsoft.Data.SqlClient;

namespace Clinic360.Services
{
    public sealed record MedicationImportResult(int Imported, int Active, int SkippedNoNappi, int DuplicatesIgnored, DateTime? EffectiveDate);

    public sealed record MedicationListInfo(int ActiveCount, string? Effective, string? File);

    /// <summary>
    /// Medication list: import of the Department of Health "Database of Medicine Prices" spreadsheet
    /// and fast search for the prescription autocomplete.
    /// </summary>
    public partial class DatabaseService
    {
        // =====================================================================
        //  SCHEMA
        // =====================================================================
        private void CreateMedicationTable(SqlConnection connection)
        {
            ExecuteNonQuery(connection, @"
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'Medications' AND xtype = 'U')
                BEGIN
                    CREATE TABLE Medications (
                        MedicationId INT IDENTITY(1,1) PRIMARY KEY,
                        NappiCode NVARCHAR(15) NOT NULL,
                        Name NVARCHAR(200) NOT NULL,
                        Ingredients NVARCHAR(2000) NULL,        -- e.g. 'Rosuvastatin 20 mg / Ezetimibe 10 mg'
                        IngredientCount INT NOT NULL DEFAULT 1,
                        FormCode NVARCHAR(20) NULL,
                        FormName NVARCHAR(60) NULL,
                        PackSize DECIMAL(18,2) NULL,
                        Schedule NVARCHAR(30) NULL,
                        OriginatorOrGeneric NVARCHAR(20) NULL,
                        AtcCode NVARCHAR(20) NULL,
                        Sep DECIMAL(18,2) NULL,                 -- single exit price incl. VAT
                        UnitPrice DECIMAL(18,4) NULL,
                        SalesVolume BIGINT NULL,                -- used to rank popular products first
                        IsActive BIT NOT NULL DEFAULT 1,
                        StatusNote NVARCHAR(200) NULL
                    );
                END");

            ExecuteNonQuery(connection, @"
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Medications_Nappi')
                    CREATE INDEX IX_Medications_Nappi ON Medications (NappiCode);
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Medications_Name')
                    CREATE INDEX IX_Medications_Name ON Medications (Name);");
        }

        // =====================================================================
        //  SEARCH
        // =====================================================================
        private static string EscapeLike(string s) =>
            s.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");

        /// <summary>
        /// Every typed word must appear in the name or the ingredients.
        /// Ranking: name starts with the first word, then a word in the name starts with it, then ingredient-only
        /// matches; single-ingredient products before combinations; then best-selling first.
        /// </summary>
        public List<MedicationSuggestion> SearchMedications(string query, int take = 8)
        {
            var tokens = Regex.Split((query ?? "").Trim(), @"\s+")
                              .Where(t => t.Length > 0).Take(4).Select(EscapeLike).ToList();
            var list = new List<MedicationSuggestion>();
            if (tokens.Count == 0) return list;

            var sql = new StringBuilder(@"
                SELECT TOP (@Take) NappiCode, Name, Ingredients, FormName, FormCode, PackSize, Schedule, OriginatorOrGeneric, Sep
                FROM Medications
                WHERE IsActive = 1");
            for (int i = 0; i < tokens.Count; i++)
                sql.Append($" AND (Name LIKE @c{i} OR Ingredients LIKE @c{i})");
            sql.Append(@"
                ORDER BY CASE WHEN Name LIKE @prefix THEN 0 WHEN Name LIKE @word THEN 1 ELSE 2 END,
                         IngredientCount, SalesVolume DESC, Name");

            using var c = Open();
            using var cmd = new SqlCommand(sql.ToString(), c);
            cmd.Parameters.AddWithValue("@Take", take);
            cmd.Parameters.AddWithValue("@prefix", tokens[0] + "%");
            cmd.Parameters.AddWithValue("@word", "% " + tokens[0] + "%");
            for (int i = 0; i < tokens.Count; i++)
                cmd.Parameters.AddWithValue($"@c{i}", "%" + tokens[i] + "%");

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new MedicationSuggestion
                {
                    Nappi = r["NappiCode"].ToString()!,
                    Name = r["Name"].ToString()!,
                    Ingredients = r["Ingredients"] as string,
                    Form = (r["FormName"] as string) ?? (r["FormCode"] as string),
                    PackSize = r["PackSize"] == DBNull.Value ? null : Convert.ToDecimal(r["PackSize"]),
                    Schedule = r["Schedule"] as string,
                    Type = r["OriginatorOrGeneric"] as string,
                    Price = r["Sep"] == DBNull.Value ? null : Convert.ToDecimal(r["Sep"])
                });
            }
            return list;
        }

        public MedicationListInfo GetMedicationListInfo()
        {
            var count = Convert.ToInt32(ExecuteScalar("SELECT COUNT(*) FROM Medications WHERE IsActive = 1") ?? 0);
            var s = GetSettings();
            return new MedicationListInfo(count, s.GetValueOrDefault("MedicationList.Effective"), s.GetValueOrDefault("MedicationList.File"));
        }

        /// <summary>True when the table is empty, a different file is on disk, or the file was modified after the last import.</summary>
        public bool MedicationListNeedsImport(string path)
        {
            var count = Convert.ToInt32(ExecuteScalar("SELECT COUNT(*) FROM Medications") ?? 0);
            if (count == 0) return true;

            var s = GetSettings();
            if (!string.Equals(s.GetValueOrDefault("MedicationList.File"), Path.GetFileName(path), StringComparison.OrdinalIgnoreCase))
                return true;

            return DateTimeOffset.TryParse(s.GetValueOrDefault("MedicationList.ImportedAt"), CultureInfo.InvariantCulture,
                       DateTimeStyles.None, out var importedAt)
                   && File.GetLastWriteTimeUtc(path) > importedAt.UtcDateTime;
        }

        // =====================================================================
        //  IMPORT
        // =====================================================================
        private sealed class MedBuilder
        {
            public string Nappi = "";
            public string Name = "";
            public List<string> Ingredients = new();
            public string? FormCode, Schedule, Originator, Atc, Status;
            public decimal? PackSize, Sep, UnitPrice;
            public long? Volume;

            public void AddIngredient(string piece)
            {
                if (piece.Length > 0 && !Ingredients.Contains(piece, StringComparer.OrdinalIgnoreCase))
                    Ingredients.Add(piece);
            }
        }

        private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);
        private static readonly Regex InactiveStatus =
            new(@"discontinu|discountinu|dormant|medical device", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Dictionary<string, string> FormNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["TAB"] = "Tablet",
            ["FCT"] = "Film-coated tablet",
            ["CAP"] = "Capsule",
            ["INJ"] = "Injection",
            ["INF"] = "Infusion",
            ["SYR"] = "Syrup",
            ["SUS"] = "Suspension",
            ["SOL"] = "Solution",
            ["CRE"] = "Cream",
            ["OIN"] = "Ointment",
            ["GEL"] = "Gel",
            ["POW"] = "Powder",
            ["PFS"] = "Pre-filled syringe",
            ["ODT"] = "Orally disintegrating tablet"
        };

        private static string Clean(string? s) => string.IsNullOrWhiteSpace(s) ? "" : Whitespace.Replace(s, " ").Trim();

        private static string CellText(IXLCell cell)
        {
            if (cell.IsEmpty()) return "";
            if (cell.DataType == XLDataType.Number)
                return cell.GetDouble().ToString("0.######", CultureInfo.InvariantCulture); // dot decimals, no scientific notation
            if (cell.DataType == XLDataType.DateTime)
                return cell.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return Clean(cell.GetString());
        }

        private static decimal? CellDecimal(IXLCell cell)
        {
            if (cell.IsEmpty()) return null;
            if (cell.DataType == XLDataType.Number)
            {
                var d = cell.GetDouble();
                return double.IsNaN(d) || double.IsInfinity(d) ? null : (decimal)d;
            }
            return decimal.TryParse(CellText(cell).Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;
        }

        private static DateTime? CellDate(IXLCell cell)
        {
            if (cell.IsEmpty()) return null;
            if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime();
            return DateTime.TryParse(CellText(cell), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        }

        private static string CleanIngredient(string s) =>
            s.Length > 0 && !s.Any(char.IsLower) ? char.ToUpper(s[0]) + s[1..].ToLowerInvariant() : s; // "PARACETAMOL" -> "Paracetamol"

        private static string? NormaliseSchedule(string s)
        {
            if (s.Length == 0) return null;
            var m = Regex.Match(s, @"^S?\s*(\d)$", RegexOptions.IgnoreCase);       // "S 3", "4", "S4" -> S3 / S4
            return m.Success ? "S" + m.Groups[1].Value : s;
        }

        private static string? NormaliseOriginator(string s) =>
            s.StartsWith("Or", StringComparison.OrdinalIgnoreCase) ? "Originator"      // also fixes "Orginator"/"Origintor"
            : s.StartsWith("Gen", StringComparison.OrdinalIgnoreCase) ? "Generic" : null;

        private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
        private static string Trunc(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

        /// <summary>
        /// Reads the Department of Health price spreadsheet. Layout rules (checked against the 1 October 2026 file):
        ///  - A row with a NAPPI code starts a product.
        ///  - Rows without a NAPPI code and without a product name are extra ingredients of the product above (combination products).
        ///  - Rows with a name but no NAPPI code cannot be identified and are skipped.
        ///  - Repeated NAPPI codes keep the first row (or the first row that has a price).
        /// Columns are found by their header text, so a reordered file still imports.
        /// </summary>
        private static (List<MedBuilder> Products, int SkippedNoNappi, int Duplicates, DateTime? Effective) ParseMedicationWorkbook(string path)
        {
            using var wb = new XLWorkbook(path);
            var ws = wb.Worksheets.First();

            var headerRow = ws.FirstRowUsed() ?? throw new InvalidDataException("The spreadsheet is empty.");
            var headers = new Dictionary<string, int>();
            foreach (var cell in headerRow.CellsUsed())
                headers.TryAdd(Clean(cell.GetString()).ToLowerInvariant(), cell.Address.ColumnNumber);

            int Find(Func<string, bool> match) => headers.FirstOrDefault(kv => match(kv.Key)).Value; // 0 when not found

            int cNappi = Find(h => h.Contains("nappi")), cName = Find(h => h.Contains("proprietary name")),
                cIng = Find(h => h.Contains("active ingredient")), cStr = Find(h => h == "strength"),
                cUnit = Find(h => h == "unit"), cForm = Find(h => h.Contains("dosage form")),
                cPack = Find(h => h == "pack size"), cSched = Find(h => h == "schedule"),
                cSep = Find(h => h == "sep"), cUPrice = Find(h => h == "unit price"),
                cAtc = Find(h => h.StartsWith("atc")), cStatus = Find(h => h == "status"),
                cOrig = Find(h => h.Contains("originator")), cVol = Find(h => h.StartsWith("volume of sales")),
                cEff = Find(h => h.Contains("effective date"));

            if (cNappi == 0 || cName == 0 || cIng == 0)
                throw new InvalidDataException("This doesn't look like the Database of Medicine Prices: the NAPPI code, proprietary name or active ingredient column is missing.");

            string T(IXLRow r, int col) => col == 0 ? "" : CellText(r.Cell(col));

            decimal? Money(IXLRow r, int col, int decimals)
            {
                if (col == 0) return null;
                var v = CellDecimal(r.Cell(col));
                if (v.HasValue) return Math.Round(v.Value, decimals);
                return null;
            }

            long? Whole(IXLRow r, int col)
            {
                if (col == 0) return null;
                var v = CellDecimal(r.Cell(col));
                if (v.HasValue) return (long)v.Value;
                return null;
            }

            var byNappi = new Dictionary<string, MedBuilder>();
            var ordered = new List<MedBuilder>();
            MedBuilder? current = null;
            int noNappi = 0, duplicates = 0;
            DateTime? latest = null;
            var sane = DateTime.Today.AddYears(1);

            foreach (var row in ws.RowsUsed().Skip(1))
            {
                var nappi = T(row, cNappi);
                var name = T(row, cName);
                var ingredient = CleanIngredient(T(row, cIng));
                var strength = T(row, cStr);
                var unit = T(row, cUnit);
                var piece = ingredient.Length == 0 ? "" :
                    strength.Length == 0 ? ingredient : $"{ingredient} {strength}{(unit.Length > 0 ? " " + unit : "")}";

                bool hasNappi = nappi.Length is >= 7 and <= 12 && nappi.All(char.IsDigit);

                if (!hasNappi)
                {
                    if (name.Length == 0 && piece.Length > 0 && current != null) current.AddIngredient(piece); // extra ingredient
                    else if (name.Length > 0) { noNappi++; current = null; }
                    continue;
                }

                var eff = cEff == 0 ? null : CellDate(row.Cell(cEff));
                if (eff.HasValue && eff.Value <= sane && (!latest.HasValue || eff.Value > latest.Value)) latest = eff;

                var b = new MedBuilder
                {
                    Nappi = nappi,
                    Name = name.Length > 0 ? name : (piece.Length > 0 ? piece : nappi),
                    FormCode = NullIfEmpty(T(row, cForm)),
                    PackSize = cPack == 0 ? null : CellDecimal(row.Cell(cPack)),
                    Schedule = NormaliseSchedule(T(row, cSched)),
                    Originator = NormaliseOriginator(T(row, cOrig)),
                    Atc = NullIfEmpty(T(row, cAtc)),
                    Status = NullIfEmpty(T(row, cStatus)),
                    Sep = Money(row, cSep, 2),
                    UnitPrice = Money(row, cUPrice, 4),
                    Volume = Whole(row, cVol)
                };
                b.AddIngredient(piece);

                if (byNappi.TryGetValue(nappi, out var existing))
                {
                    if (name.Length == 0) { existing.AddIngredient(piece); current = existing; }           // same product, next ingredient
                    else if (existing.Sep == null && b.Sep != null)                                          // better duplicate: has a price
                    {
                        ordered[ordered.IndexOf(existing)] = b;
                        byNappi[nappi] = b;
                        current = b;
                    }
                    else { duplicates++; current = null; }                                                   // ignore later duplicate rows
                    continue;
                }

                byNappi[nappi] = b;
                ordered.Add(b);
                current = b;
            }

            return (ordered, noNappi, duplicates, latest);
        }

        /// <summary>Replaces the Medications table with the contents of the spreadsheet (all-or-nothing).</summary>
        public MedicationImportResult ImportMedicationsFromExcel(string path)
        {
            var (products, skipped, dupes, effective) = ParseMedicationWorkbook(path);
            if (products.Count == 0) throw new InvalidDataException("No medicines were found in the spreadsheet.");

            var table = new DataTable();
            table.Columns.Add("NappiCode", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Ingredients", typeof(string));
            table.Columns.Add("IngredientCount", typeof(int));
            table.Columns.Add("FormCode", typeof(string));
            table.Columns.Add("FormName", typeof(string));
            table.Columns.Add("PackSize", typeof(decimal));
            table.Columns.Add("Schedule", typeof(string));
            table.Columns.Add("OriginatorOrGeneric", typeof(string));
            table.Columns.Add("AtcCode", typeof(string));
            table.Columns.Add("Sep", typeof(decimal));
            table.Columns.Add("UnitPrice", typeof(decimal));
            table.Columns.Add("SalesVolume", typeof(long));
            table.Columns.Add("IsActive", typeof(bool));
            table.Columns.Add("StatusNote", typeof(string));

            int active = 0;
            foreach (var p in products)
            {
                bool isActive = p.Status == null || !InactiveStatus.IsMatch(p.Status);
                if (isActive) active++;

                table.Rows.Add(
                    p.Nappi,
                    Trunc(p.Name, 200),
                    p.Ingredients.Count == 0 ? DBNull.Value : Trunc(string.Join(" / ", p.Ingredients), 2000),
                    Math.Max(1, p.Ingredients.Count),
                    (object?)p.FormCode ?? DBNull.Value,
                    p.FormCode != null && FormNames.TryGetValue(p.FormCode, out var fn) ? fn : (object?)p.FormCode ?? DBNull.Value,
                    (object?)p.PackSize ?? DBNull.Value,
                    (object?)p.Schedule ?? DBNull.Value,
                    (object?)p.Originator ?? DBNull.Value,
                    (object?)p.Atc ?? DBNull.Value,
                    (object?)p.Sep ?? DBNull.Value,
                    (object?)p.UnitPrice ?? DBNull.Value,
                    (object?)p.Volume ?? DBNull.Value,
                    isActive,
                    p.Status == null ? DBNull.Value : Trunc(p.Status, 200));
            }

            using (var c = Open())
            using (var tx = c.BeginTransaction())
            {
                try
                {
                    using (var del = new SqlCommand("DELETE FROM Medications", c, tx)) del.ExecuteNonQuery();

                    using var bulk = new SqlBulkCopy(c, SqlBulkCopyOptions.Default, tx)
                    {
                        DestinationTableName = "Medications",
                        BatchSize = 2000,
                        BulkCopyTimeout = 120
                    };
                    foreach (DataColumn col in table.Columns) bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);
                    bulk.WriteToServer(table);

                    tx.Commit();
                }
                catch
                {
                    try { tx.Rollback(); } catch { /* already rolled back */ }
                    throw;
                }
            }

            SaveSettings(new Dictionary<string, string>
            {
                ["MedicationList.File"] = Path.GetFileName(path),
                ["MedicationList.ImportedAt"] = DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture),
                ["MedicationList.Effective"] = effective?.ToString("d MMMM yyyy", CultureInfo.InvariantCulture) ?? "",
                ["MedicationList.Count"] = active.ToString(CultureInfo.InvariantCulture)
            });

            return new MedicationImportResult(products.Count, active, skipped, dupes, effective);
        }
    }
}