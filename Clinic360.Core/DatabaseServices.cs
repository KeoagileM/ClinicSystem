using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using Clinic360.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NpgsqlTypes;

namespace Clinic360.Services
{
    // "partial": other parts live in DatabaseServices.Medications.cs, DatabaseService.PatientAppointments.cs,
    // DatabaseService.PatientDashboard.cs and DatabaseService.PatientRecords.cs
    public partial class DatabaseService
    {
        private readonly string _connectionString;

        private static readonly string[] AvatarColors = { "av-blue", "av-green", "av-purple", "av-amber", "av-slate" };
        private static readonly string[] DoctorPalette =
        {
            "#0ea5e9", "#10b981", "#8b5cf6", "#f59e0b", "#ef4444", "#14b8a6",
            "#6366f1", "#ec4899", "#84cc16", "#06b6d4", "#f97316", "#d946ef"
        };

        // =====================================================================
        //  CLINIC TIME ZONE
        //  PostgreSQL stores every moment in UTC. The clinic works in South African time,
        //  so we convert when we save (FromClinicTime) and when we read (ToClinic).
        // =====================================================================
        private const string ClinicZoneSql = "Africa/Johannesburg";   // used inside SQL text
        private static readonly TimeZoneInfo ClinicZone = FindClinicZone();

        private static TimeZoneInfo FindClinicZone()
        {
            foreach (var id in new[] { "Africa/Johannesburg", "South Africa Standard Time" })
            {
                try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
                catch (TimeZoneNotFoundException) { }
                catch (InvalidTimeZoneException) { }
            }
            return TimeZoneInfo.Local;
        }

        /// <summary>Turns a clinic wall-clock time (e.g. 09:00 in Johannesburg) into the UTC moment to store.</summary>
        public static DateTimeOffset FromClinicTime(DateTime wallClock)
        {
            var w = DateTime.SpecifyKind(wallClock, DateTimeKind.Unspecified);
            return new DateTimeOffset(w, ClinicZone.GetUtcOffset(w)).ToUniversalTime();
        }

        private static DateTimeOffset ToClinic(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, ClinicZone);

        /// <summary>The current wall-clock time at the clinic (South Africa), whatever time zone the server runs in.</summary>
        public static DateTime ClinicNow => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ClinicZone);

        /// <summary>Today's date at the clinic (midnight).</summary>
        public static DateTime ClinicToday => ClinicNow.Date;

        /// <summary>Converts a UTC DateTime (e.g. a "Z" time sent by the phone app) to clinic wall-clock time.</summary>
        public static DateTime ToClinicTime(DateTime utc) =>
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), ClinicZone);

        private static DateTimeOffset ReadTs(NpgsqlDataReader r, string column)
            => ToClinic(r.GetFieldValue<DateTimeOffset>(r.GetOrdinal(column)));

        private static DateTimeOffset? ReadTsN(NpgsqlDataReader r, string column)
        {
            var i = r.GetOrdinal(column);
            return r.IsDBNull(i) ? null : ToClinic(r.GetFieldValue<DateTimeOffset>(i));
        }

        // =====================================================================
        //  PARAMETER HELPERS
        // =====================================================================
        private static NpgsqlParameter Ts(string name, DateTimeOffset value) =>
            new(name, NpgsqlDbType.TimestampTz) { Value = value.ToUniversalTime() };

        private static NpgsqlParameter Txt(string name, string? value) =>
            new(name, NpgsqlDbType.Text) { Value = (object?)value ?? DBNull.Value };

        private static NpgsqlParameter Int(string name, int? value) =>
            new(name, NpgsqlDbType.Integer) { Value = value.HasValue ? value.Value : DBNull.Value };

        private static object Db(object? value) => value ?? DBNull.Value;

        private static void SafeRollback(NpgsqlTransaction tx)
        {
            try { tx.Rollback(); } catch { /* already rolled back */ }
        }

        // =====================================================================
        //  STARTUP
        //  The Supabase database and tables already exist (supabase_schema.sql),
        //  so we only store the connection string and check we can reach it.
        // =====================================================================
        public DatabaseService(IConfiguration configuration)
        {
            var raw = configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(raw))
                throw new InvalidOperationException("ConnectionStrings:DefaultConnection is missing. Put your Supabase connection string in User Secrets.");

            var builder = new NpgsqlConnectionStringBuilder(raw);

            // Supabase's pooler only has a handful of connections. Two apps share it, so stay small.
            if (builder.MaxPoolSize == 100) builder.MaxPoolSize = 10;

            _connectionString = builder.ConnectionString;

            try
            {
                using var test = Open();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Could not connect to the database: {ex.Message}");
                throw;
            }
        }

        private NpgsqlConnection Open()
        {
            var c = new NpgsqlConnection(_connectionString);
            c.Open();
            return c;
        }

        private static (DateTimeOffset From, DateTimeOffset To) Span(DateTime from, DateTime toExclusive) =>
            (FromClinicTime(from.Date), FromClinicTime(toExclusive.Date));

        private static string GenerateDoctorColor(int doctorId)
        {
            int index = (doctorId - 1) % DoctorPalette.Length;
            if (index < 0) index = Math.Abs(index);
            return DoctorPalette[index];
        }

        // =====================================================================
        //  CLINICAL: consultations, prescriptions, audit
        // =====================================================================

        /// <summary>
        /// Completes a consultation in a single transaction. Returns false when the appointment
        /// is not assigned to this doctor, is not checked in / in progress, or was already completed.
        /// </summary>
        public bool SaveConsultation(string doctorEmail, int appointmentId, string diagnosis,
                                     IEnumerable<PrescriptionLine> items)
        {
            using var connection = Open();
            using var tx = connection.BeginTransaction();

            try
            {
                int patientId, doctorId;
                string userId;

                using (var cmd = new NpgsqlCommand(@"
                    SELECT a.PatientId, a.DoctorId, u.Id
                    FROM Appointments a
                    INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                    INNER JOIN AspNetUsers u ON d.UserId = u.Id
                    WHERE a.AppointmentId = @Id AND lower(u.Email) = lower(@Email)
                      AND a.Status IN ('CheckedIn', 'InProgress')
                    FOR UPDATE OF a", connection, tx))
                {
                    cmd.Parameters.AddWithValue("@Id", appointmentId);
                    cmd.Parameters.AddWithValue("@Email", doctorEmail);
                    using var r = cmd.ExecuteReader();
                    if (!r.Read()) { r.Close(); tx.Rollback(); return false; }
                    patientId = r.GetInt32(0);
                    doctorId = r.GetInt32(1);
                    userId = r.GetString(2);
                }

                int consultationId;
                using (var cmd = new NpgsqlCommand(@"
                    INSERT INTO Consultations (AppointmentId, PatientId, DoctorId, Diagnosis, CompletedAt)
                    VALUES (@A, @P, @D, @Diag, now())
                    RETURNING ConsultationId", connection, tx))
                {
                    cmd.Parameters.AddWithValue("@A", appointmentId);
                    cmd.Parameters.AddWithValue("@P", patientId);
                    cmd.Parameters.AddWithValue("@D", doctorId);
                    cmd.Parameters.Add(Txt("@Diag", diagnosis?.Trim()));
                    consultationId = Convert.ToInt32(cmd.ExecuteScalar());
                }

                using (var cmd = new NpgsqlCommand(
                    "UPDATE Appointments SET Status = 'Completed' WHERE AppointmentId = @Id", connection, tx))
                {
                    cmd.Parameters.AddWithValue("@Id", appointmentId);
                    cmd.ExecuteNonQuery();
                }

                var valid = (items ?? Enumerable.Empty<PrescriptionLine>())
                    .Where(i => !string.IsNullOrWhiteSpace(i.Medication)).ToList();

                if (valid.Count > 0)
                {
                    int prescriptionId;
                    using (var cmd = new NpgsqlCommand(@"
                        INSERT INTO Prescriptions (ConsultationId, DoctorId)
                        VALUES (@C, @D)
                        RETURNING PrescriptionId", connection, tx))
                    {
                        cmd.Parameters.AddWithValue("@C", consultationId);
                        cmd.Parameters.AddWithValue("@D", doctorId);
                        prescriptionId = Convert.ToInt32(cmd.ExecuteScalar());
                    }

                    foreach (var item in valid)
                    {
                        // NappiCode is only stored when it exists in the medication list (a tampered or stale code becomes NULL)
                        using var cmd = new NpgsqlCommand(@"
                            INSERT INTO PrescriptionItems (PrescriptionId, MedicationName, DosageInstructions, Quantity, NappiCode)
                            VALUES (@P, @M, @Dose, @Q, (SELECT NappiCode FROM Medications WHERE NappiCode = @N LIMIT 1))", connection, tx);
                        cmd.Parameters.AddWithValue("@P", prescriptionId);
                        cmd.Parameters.AddWithValue("@M", item.Medication.Trim());
                        cmd.Parameters.Add(Txt("@Dose", string.IsNullOrWhiteSpace(item.Dosage) ? null : item.Dosage.Trim()));
                        cmd.Parameters.AddWithValue("@Q", Math.Max(1, item.Quantity));
                        cmd.Parameters.Add(Txt("@N", string.IsNullOrWhiteSpace(item.NappiCode) ? null : item.NappiCode.Trim()));
                        cmd.ExecuteNonQuery();
                    }
                }

                using (var cmd = new NpgsqlCommand(@"
                    INSERT INTO AuditLogs (UserId, Action, EntityType, EntityId, Details)
                    SELECT @U, 'Patient Done', 'Appointment', @E,
                           CONCAT(pu.FirstName, ' ', pu.LastName, ' (', p.PatientNumber, ') consultation completed')
                    FROM Patients p INNER JOIN AspNetUsers pu ON p.UserId = pu.Id
                    WHERE p.PatientId = @P", connection, tx))
                {
                    cmd.Parameters.Add(Txt("@U", userId));
                    cmd.Parameters.Add(Txt("@E", appointmentId.ToString()));
                    cmd.Parameters.AddWithValue("@P", patientId);
                    cmd.ExecuteNonQuery();
                }

                if (valid.Count > 0)
                {
                    using var cmd = new NpgsqlCommand(@"
                        INSERT INTO AuditLogs (UserId, Action, EntityType, EntityId, Details)
                        VALUES (@U, 'Prescription Issued', 'Appointment', @E, @Details)", connection, tx);
                    cmd.Parameters.Add(Txt("@U", userId));
                    cmd.Parameters.Add(Txt("@E", appointmentId.ToString()));
                    cmd.Parameters.Add(Txt("@Details", $"{valid.Count} medication item(s)"));
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();
                return true;
            }
            catch
            {
                SafeRollback(tx);
                throw;
            }
        }

        /// <summary>True if the doctor has at least one appointment with this patient.</summary>
        public bool DoctorHasTreatedPatient(string doctorEmail, int patientId)
        {
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT CASE WHEN EXISTS (
                    SELECT 1 FROM Appointments a
                    INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                    INNER JOIN AspNetUsers u ON d.UserId = u.Id
                    WHERE lower(u.Email) = lower(@E) AND a.PatientId = @P) THEN 1 ELSE 0 END", c);
            cmd.Parameters.AddWithValue("@E", doctorEmail);
            cmd.Parameters.AddWithValue("@P", patientId);
            return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
        }

        /// <summary>Writes an audit row. A missing or unknown userId is stored as NULL (shown as "System").</summary>
        public void LogAudit(string? userId, string action, string entityType, string entityId, string? details = null)
        {
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                INSERT INTO AuditLogs (UserId, Action, EntityType, EntityId, Details, Timestamp)
                VALUES ((SELECT Id FROM AspNetUsers WHERE Id = @UserId), @Action, @EntityType, @EntityId, @Details, now())", c);
            cmd.Parameters.Add(Txt("@UserId", userId));
            cmd.Parameters.Add(Txt("@Action", Cut(action, 100)));
            cmd.Parameters.Add(Txt("@EntityType", Cut(entityType, 100)));
            cmd.Parameters.Add(Txt("@EntityId", Cut(entityId, 100)));
            cmd.Parameters.Add(Txt("@Details", details == null ? null : Cut(details, 500)));
            cmd.ExecuteNonQuery();
        }

        public void LogAuditByEmail(string? email, string action, string entityType, string entityId, string? details = null)
            => LogAudit(string.IsNullOrEmpty(email) ? null : GetUserIdByEmail(email), action, entityType, entityId, details);

        /// <summary>For logging that must never stop the action itself (for example signing in).</summary>
        private void TryLog(string? userId, string action, string entityType, string entityId, string? details = null)
        {
            try { LogAudit(userId, action, entityType, entityId, details); }
            catch (NpgsqlException ex) { Console.WriteLine($"Audit log failed: {ex.Message}"); }
        }

        private static string Cut(string value, int max) => value.Length <= max ? value : value.Substring(0, max);

        public string DescribeAppointment(int appointmentId)
        {
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT a.StartTime, pu.FirstName AS PFirst, pu.LastName AS PLast, pu.Email AS PEmail,
                       du.FirstName AS DFirst, du.LastName AS DLast, du.Email AS DEmail
                FROM Appointments a
                INNER JOIN Patients p ON a.PatientId = p.PatientId
                INNER JOIN AspNetUsers pu ON p.UserId = pu.Id
                INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                INNER JOIN AspNetUsers du ON d.UserId = du.Id
                WHERE a.AppointmentId = @Id", c);
            cmd.Parameters.AddWithValue("@Id", appointmentId);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return $"Appointment {appointmentId}";

            var patient = NameHelper.Display(r["PFirst"] as string, r["PLast"] as string, r["PEmail"] as string, "Patient");
            var doctor = NameHelper.Doctor(r["DFirst"] as string, r["DLast"] as string, r["DEmail"] as string);
            return $"{patient} with {doctor} on {ReadTs(r, "StartTime"):dd MMM yyyy HH:mm}";
        }

        public List<ConsultationHistoryViewModel> GetConsultationHistory(int patientId)
        {
            var list = new List<ConsultationHistoryViewModel>();
            var byId = new Dictionary<int, ConsultationHistoryViewModel>();

            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT c.ConsultationId, c.CompletedAt, c.Diagnosis,
                       pit.PrescriptionItemId, pit.MedicationName, pit.DosageInstructions, pit.Quantity,
                       u.FirstName, u.LastName, u.Email AS DoctorEmail
                FROM Consultations c
                INNER JOIN Doctors d ON c.DoctorId = d.DoctorId
                INNER JOIN AspNetUsers u ON d.UserId = u.Id
                LEFT JOIN Prescriptions p ON c.ConsultationId = p.ConsultationId
                LEFT JOIN PrescriptionItems pit ON p.PrescriptionId = pit.PrescriptionId
                WHERE c.PatientId = @PatientId
                ORDER BY c.CompletedAt DESC NULLS LAST, c.ConsultationId DESC, pit.PrescriptionItemId", c);
            cmd.Parameters.AddWithValue("@PatientId", patientId);

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                int cId = Convert.ToInt32(r["ConsultationId"]);
                if (!byId.TryGetValue(cId, out var record))
                {
                    record = new ConsultationHistoryViewModel
                    {
                        ConsultationId = cId,
                        Date = ReadTsN(r, "CompletedAt") ?? DateTimeOffset.MinValue,
                        Diagnosis = r["Diagnosis"] as string ?? "No diagnosis recorded",
                        DoctorName = NameHelper.Doctor(r["FirstName"] as string, r["LastName"] as string, r["DoctorEmail"] as string)
                    };
                    byId[cId] = record;
                    list.Add(record);
                }

                if (r["PrescriptionItemId"] != DBNull.Value)
                {
                    record.Items.Add(new PrescriptionItemViewModel
                    {
                        MedicationName = r["MedicationName"].ToString()!,
                        DosageInstructions = r["DosageInstructions"] as string,
                        Quantity = Convert.ToInt32(r["Quantity"])
                    });
                }
            }
            return list;
        }

        // =====================================================================
        //  AUTH
        //  Email matching ignores upper/lower case (SQL Server did this by default, PostgreSQL does not).
        // =====================================================================
        public string? Login(string email, string password)
        {
            string? userId = null, storedHash = null, role = null;

            using var connection = Open();
            using (var cmd = new NpgsqlCommand(@"
                SELECT u.Id, u.PasswordHash, r.Name AS Role
                FROM AspNetUsers u
                LEFT JOIN AspNetUserRoles ur ON u.Id = ur.UserId
                LEFT JOIN AspNetRoles r ON ur.RoleId = r.Id
                WHERE lower(u.Email) = lower(@Email) AND u.IsActive = TRUE", connection))
            {
                cmd.Parameters.AddWithValue("@Email", email);
                using var reader = cmd.ExecuteReader();
                if (reader.Read())
                {
                    userId = reader["Id"].ToString();
                    storedHash = reader["PasswordHash"] as string;
                    role = reader["Role"] as string;
                }
            }

            if (userId == null || storedHash == null || !PasswordHelper.Verify(password, storedHash, out bool needsUpgrade))
            {
                TryLog(userId, "Failed Sign-in", "User", email, "Wrong password, unknown email or inactive account");
                return null;
            }

            if (needsUpgrade)
            {
                using var up = new NpgsqlCommand("UPDATE AspNetUsers SET PasswordHash = @H WHERE Id = @Id", connection);
                up.Parameters.AddWithValue("@H", PasswordHelper.Hash(password));
                up.Parameters.AddWithValue("@Id", userId);
                up.ExecuteNonQuery();
            }

            TryLog(userId, "Signed In", "User", email, $"Role: {role ?? "Patient"}");
            return role ?? "Patient";
        }

        public string GetUserIdByEmail(string email)
        {
            var id = ExecuteScalar("SELECT Id FROM AspNetUsers WHERE lower(Email) = lower(@E) LIMIT 1",
                new NpgsqlParameter("@E", email));
            return id?.ToString() ?? string.Empty;
        }

        public string GetUserDisplayName(string email)
        {
            if (string.IsNullOrEmpty(email)) return "User";

            using var c = Open();
            using var cmd = new NpgsqlCommand("SELECT FirstName, LastName FROM AspNetUsers WHERE lower(Email) = lower(@E) LIMIT 1", c);
            cmd.Parameters.AddWithValue("@E", email);
            using var r = cmd.ExecuteReader();
            return r.Read()
                ? NameHelper.Display(r["FirstName"] as string, r["LastName"] as string, email, "User")
                : NameHelper.Display(null, null, email, "User");
        }

        /// <summary>One round-trip with everything the doctor layout needs (name, today's counts, unread).</summary>
        public DoctorLayoutSummary GetDoctorLayoutSummary(string email)
        {
            var today = ClinicToday;
            var (from, to) = Span(today, today.AddDays(1));

            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT u.FirstName, u.LastName, u.Email,
                    (SELECT COUNT(*) FROM Appointments a INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                      WHERE d.UserId = u.Id AND a.StartTime >= @From AND a.StartTime < @To
                        AND a.Status NOT IN ('Cancelled', 'NoShow')) AS Total,
                    (SELECT COUNT(*) FROM Appointments a INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                      WHERE d.UserId = u.Id AND a.StartTime >= @From AND a.StartTime < @To
                        AND a.Status = 'Completed') AS Completed,
                    (SELECT COUNT(*) FROM Notifications n
                      WHERE n.ReadAt IS NULL AND (n.ReceiverUserId = u.Id OR n.UserId = u.Id)) AS Unread
                FROM AspNetUsers u
                WHERE lower(u.Email) = lower(@Email)
                LIMIT 1", c);
            cmd.Parameters.Add(Ts("@From", from));
            cmd.Parameters.Add(Ts("@To", to));
            cmd.Parameters.AddWithValue("@Email", email);

            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                return new DoctorLayoutSummary(
                    NameHelper.Doctor(r["FirstName"] as string, r["LastName"] as string, r["Email"] as string),
                    Convert.ToInt32(r["Total"]), Convert.ToInt32(r["Completed"]), Convert.ToInt32(r["Unread"]));
            }
            return new DoctorLayoutSummary(NameHelper.Doctor(null, null, email), 0, 0, 0);
        }

        // =====================================================================
        //  APPOINTMENTS
        // =====================================================================

        /// <summary>The one query behind every appointment list. toExclusive is an exclusive upper bound.</summary>
        private List<AppointmentViewModel> QueryAppointments(DateTime? from, DateTime? toExclusive, string? doctorEmail)
        {
            var list = new List<AppointmentViewModel>();
            var sql = new StringBuilder(@"
                SELECT a.AppointmentId, a.StartTime, a.Status, a.Reason, a.PatientId, a.CheckedInAt, d.DoctorId, p.PatientNumber,
                       pu.FirstName AS PFirst, pu.LastName AS PLast, pu.Email AS PEmail,
                       du.FirstName AS DFirst, du.LastName AS DLast, du.Email AS DEmail
                FROM Appointments a
                LEFT JOIN Patients p ON a.PatientId = p.PatientId
                LEFT JOIN AspNetUsers pu ON p.UserId = pu.Id
                LEFT JOIN Doctors d ON a.DoctorId = d.DoctorId
                LEFT JOIN AspNetUsers du ON d.UserId = du.Id
                WHERE 1 = 1");

            if (from.HasValue) sql.Append(" AND a.StartTime >= @From");
            if (toExclusive.HasValue) sql.Append(" AND a.StartTime < @To");
            if (doctorEmail != null) sql.Append(" AND lower(du.Email) = lower(@DocEmail)");
            sql.Append(" ORDER BY a.StartTime");

            using var c = Open();
            using var cmd = new NpgsqlCommand(sql.ToString(), c);
            if (from.HasValue) cmd.Parameters.Add(Ts("@From", FromClinicTime(from.Value.Date)));
            if (toExclusive.HasValue) cmd.Parameters.Add(Ts("@To", FromClinicTime(toExclusive.Value.Date)));
            if (doctorEmail != null) cmd.Parameters.AddWithValue("@DocEmail", doctorEmail);

            using var r = cmd.ExecuteReader();
            int i = 0;
            while (r.Read())
            {
                var patientName = NameHelper.Display(r["PFirst"] as string, r["PLast"] as string,
                                                     r["PEmail"] as string, "Unknown Patient");
                var doctorId = r["DoctorId"] == DBNull.Value ? 0 : Convert.ToInt32(r["DoctorId"]);

                list.Add(new AppointmentViewModel
                {
                    AppointmentId = Convert.ToInt32(r["AppointmentId"]),
                    PatientId = Convert.ToInt32(r["PatientId"]),
                    DoctorId = doctorId,
                    CheckedInAt = ReadTsN(r, "CheckedInAt"),
                    PatientName = patientName,
                    PatientNumber = r["PatientNumber"] as string ?? "N/A",
                    DoctorName = NameHelper.Doctor(r["DFirst"] as string, r["DLast"] as string, r["DEmail"] as string),
                    StartTime = ReadTs(r, "StartTime"),
                    Status = r["Status"].ToString()!,
                    Reason = string.IsNullOrWhiteSpace(r["Reason"] as string) ? "General Consultation" : (string)r["Reason"],
                    AvatarInitials = NameHelper.Initials(patientName),
                    AvatarColorClass = AvatarColors[i++ % AvatarColors.Length],
                    ColorHex = GenerateDoctorColor(doctorId)
                });
            }
            return list;
        }

        public List<AppointmentViewModel> GetAppointments() => QueryAppointments(null, null, null);

        public List<AppointmentViewModel> GetAppointments(DateTime from, DateTime toExclusive, string? doctorEmail = null)
            => QueryAppointments(from, toExclusive, doctorEmail);

        public List<AppointmentViewModel> GetAppointmentsByDate(DateTime date)
            => QueryAppointments(date, date.AddDays(1), null);

        public List<AppointmentViewModel> GetAppointmentsForWeek(DateTime startDate, DateTime endDate)
            => QueryAppointments(startDate, endDate, null);

        public List<AppointmentViewModel> GetAppointmentsByDoctorEmail(string doctorEmail, DateTime date)
            => QueryAppointments(date, date.AddDays(1), doctorEmail);

        public List<AppointmentViewModel> GetAppointmentsForWeekByDoctorEmail(string doctorEmail, DateTime startDate, DateTime endDate)
            => QueryAppointments(startDate, endDate, doctorEmail);

        public List<AppointmentViewModel> GetAppointmentsByPatientId(int patientId)
        {
            var list = new List<AppointmentViewModel>();
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT a.AppointmentId, a.StartTime, a.Status, a.Reason, d.DoctorId,
                       du.FirstName, du.LastName, du.Email AS DoctorEmail
                FROM Appointments a
                LEFT JOIN Doctors d ON a.DoctorId = d.DoctorId
                LEFT JOIN AspNetUsers du ON d.UserId = du.Id
                WHERE a.PatientId = @PatientId
                ORDER BY a.StartTime DESC", c);
            cmd.Parameters.AddWithValue("@PatientId", patientId);

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var doctorId = r["DoctorId"] == DBNull.Value ? 0 : Convert.ToInt32(r["DoctorId"]);
                list.Add(new AppointmentViewModel
                {
                    AppointmentId = Convert.ToInt32(r["AppointmentId"]),
                    StartTime = ReadTs(r, "StartTime"),
                    Status = r["Status"].ToString()!,
                    Reason = string.IsNullOrWhiteSpace(r["Reason"] as string) ? "General Consultation" : (string)r["Reason"],
                    DoctorName = NameHelper.Doctor(r["FirstName"] as string, r["LastName"] as string, r["DoctorEmail"] as string),
                    ColorHex = GenerateDoctorColor(doctorId)
                });
            }
            return list;
        }

        public List<PatientViewModel> GetCheckedInPatientsByDoctorEmail(string doctorEmail)
        {
            var list = new List<PatientViewModel>();
            var (from, to) = Span(ClinicToday, ClinicToday.AddDays(1));

            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT p.PatientId, a.AppointmentId, p.PatientNumber, p.PhoneNumber, p.DateOfBirth, p.Allergies,
                       u.FirstName, u.LastName, u.Email
                FROM Appointments a
                INNER JOIN Patients p ON a.PatientId = p.PatientId
                INNER JOIN AspNetUsers u ON p.UserId = u.Id
                INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                INNER JOIN AspNetUsers du ON d.UserId = du.Id
                WHERE lower(du.Email) = lower(@Email)
                  AND a.StartTime >= @From AND a.StartTime < @To
                  AND a.Status = 'CheckedIn'
                ORDER BY a.StartTime", c);
            cmd.Parameters.AddWithValue("@Email", doctorEmail);
            cmd.Parameters.Add(Ts("@From", from));
            cmd.Parameters.Add(Ts("@To", to));

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var fullName = NameHelper.Display(r["FirstName"] as string, r["LastName"] as string, r["Email"] as string, "Patient");
                list.Add(new PatientViewModel
                {
                    PatientId = Convert.ToInt32(r["PatientId"]),
                    AppointmentId = Convert.ToInt32(r["AppointmentId"]),
                    PatientNumber = r["PatientNumber"].ToString()!,
                    FullName = fullName,
                    PhoneNumber = r["PhoneNumber"] as string is { Length: > 0 } ph ? ph : "N/A",
                    DateOfBirth = Convert.ToDateTime(r["DateOfBirth"]).ToString("dd MMM yyyy"),
                    Allergies = r["Allergies"] as string is { Length: > 0 } al ? al : "None",
                    AvatarInitials = NameHelper.Initials(fullName)
                });
            }
            return list;
        }

        public void CreateAppointment(int patientId, int doctorId, DateTime startTime, string reason)
        {
            using var c = Open();
            var start = FromClinicTime(startTime);
            var end = start.AddMinutes(30);

            using var cmd = new NpgsqlCommand(@"
                INSERT INTO Appointments (PatientId, DoctorId, StartTime, EndTime, Status, Reason)
                VALUES (@PId, @DId, @Start, @End, 'Confirmed', @Reason)", c);
            cmd.Parameters.AddWithValue("@PId", patientId);
            cmd.Parameters.AddWithValue("@DId", doctorId);
            cmd.Parameters.Add(Ts("@Start", start));
            cmd.Parameters.Add(Ts("@End", end));
            cmd.Parameters.Add(Txt("@Reason", string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()));
            cmd.ExecuteNonQuery();
        }

        public void UpdateAppointmentStatus(int appointmentId, string newStatus)
        {
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                UPDATE Appointments
                SET Status = @Status,
                    CheckedInAt = CASE WHEN @Status = 'CheckedIn' THEN now() ELSE CheckedInAt END
                WHERE AppointmentId = @Id", c);
            cmd.Parameters.Add(Txt("@Status", newStatus));
            cmd.Parameters.AddWithValue("@Id", appointmentId);
            if (cmd.ExecuteNonQuery() > 0)
                TryLog(null, $"Appointment {newStatus}", "Appointment", appointmentId.ToString(), DescribeAppointment(appointmentId));
        }

        // =====================================================================
        //  DROPDOWNS & LISTS
        // =====================================================================
        public List<SelectListItem> GetPatientsForDropdown()
        {
            var list = new List<SelectListItem>();
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT p.PatientId, pu.FirstName, pu.LastName, pu.Email
                FROM Patients p INNER JOIN AspNetUsers pu ON p.UserId = pu.Id
                ORDER BY pu.FirstName, pu.Email", c);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new SelectListItem
                {
                    Value = r["PatientId"].ToString(),
                    Text = NameHelper.Display(r["FirstName"] as string, r["LastName"] as string, r["Email"] as string, "Patient")
                });
            }
            return list;
        }

        public List<SelectListItem> GetDoctorsForDropdown()
        {
            var list = new List<SelectListItem>();
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT d.DoctorId, du.FirstName, du.LastName, du.Email
                FROM Doctors d INNER JOIN AspNetUsers du ON d.UserId = du.Id
                ORDER BY d.DoctorId", c);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new SelectListItem
                {
                    Value = r["DoctorId"].ToString(),
                    Text = NameHelper.Doctor(r["FirstName"] as string, r["LastName"] as string, r["Email"] as string)
                });
            }
            return list;
        }

        public List<DoctorFilterViewModel> GetDoctorsForFilter()
        {
            var list = new List<DoctorFilterViewModel>();
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT d.DoctorId, du.FirstName, du.LastName, du.Email
                FROM Doctors d INNER JOIN AspNetUsers du ON d.UserId = du.Id
                ORDER BY d.DoctorId", c);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var doctorId = Convert.ToInt32(r["DoctorId"]);
                list.Add(new DoctorFilterViewModel
                {
                    DoctorId = doctorId,
                    DoctorName = NameHelper.Doctor(r["FirstName"] as string, r["LastName"] as string, r["Email"] as string),
                    ColorHex = GenerateDoctorColor(doctorId)
                });
            }
            return list;
        }

        public List<SelectListItem> GetDoctorsForNotification()
        {
            var list = new List<SelectListItem>();
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT d.UserId, u.FirstName, u.LastName, u.Email
                FROM Doctors d INNER JOIN AspNetUsers u ON d.UserId = u.Id
                ORDER BY u.Email", c);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new SelectListItem
                {
                    Value = r["UserId"].ToString(),
                    Text = NameHelper.Doctor(r["FirstName"] as string, r["LastName"] as string, r["Email"] as string)
                });
            }
            return list;
        }

        public List<PatientViewModel> GetPatients(string? searchString = null)
        {
            var list = new List<PatientViewModel>();
            var sql = new StringBuilder(@"
                SELECT p.PatientId, p.PatientNumber, p.PhoneNumber, p.DateOfBirth, p.Allergies, u.FirstName, u.LastName, u.Email
                FROM Patients p INNER JOIN AspNetUsers u ON p.UserId = u.Id WHERE 1 = 1");

            bool hasSearch = !string.IsNullOrWhiteSpace(searchString);
            if (hasSearch)
                sql.Append(" AND (u.Email ILIKE @Search OR u.FirstName ILIKE @Search OR u.LastName ILIKE @Search OR p.PatientNumber ILIKE @Search OR p.PhoneNumber ILIKE @Search OR CONCAT(u.FirstName, ' ', u.LastName) ILIKE @Search)");
            sql.Append(" ORDER BY p.PatientId DESC");

            using var c = Open();
            using var cmd = new NpgsqlCommand(sql.ToString(), c);
            if (hasSearch) cmd.Parameters.AddWithValue("@Search", $"%{searchString!.Trim()}%");

            using var r = cmd.ExecuteReader();
            int i = 0;
            while (r.Read())
            {
                var email = r["Email"].ToString()!;
                var fullName = NameHelper.Display(r["FirstName"] as string, r["LastName"] as string, email, "Patient");
                list.Add(new PatientViewModel
                {
                    PatientId = Convert.ToInt32(r["PatientId"]),
                    PatientNumber = r["PatientNumber"].ToString()!,
                    FullName = fullName,
                    Email = email,
                    PhoneNumber = r["PhoneNumber"] as string is { Length: > 0 } ph ? ph : "N/A",
                    DateOfBirth = Convert.ToDateTime(r["DateOfBirth"]).ToString("dd MMM yyyy"),
                    Allergies = r["Allergies"] as string is { Length: > 0 } al ? al : "None",
                    AvatarInitials = NameHelper.Initials(fullName),
                    AvatarColorClass = AvatarColors[i++ % AvatarColors.Length]
                });
            }
            return list;
        }

        // =====================================================================
        //  REGISTRATION
        //  A UNIQUE index on NormalizedEmail (see the extra SQL) stops two people
        //  registering the same email at the same moment.
        // =====================================================================
        private static string EnsureRole(NpgsqlConnection c, NpgsqlTransaction tx, string roleName)
        {
            using var find = new NpgsqlCommand("SELECT Id FROM AspNetRoles WHERE Name = @Name", c, tx);
            find.Parameters.AddWithValue("@Name", roleName);
            if (find.ExecuteScalar() is string existing) return existing;

            var id = Guid.NewGuid().ToString();
            using var ins = new NpgsqlCommand(
                "INSERT INTO AspNetRoles (Id, Name, NormalizedName) VALUES (@Id, @Name, @Norm)", c, tx);
            ins.Parameters.AddWithValue("@Id", id);
            ins.Parameters.AddWithValue("@Name", roleName);
            ins.Parameters.AddWithValue("@Norm", roleName.ToUpperInvariant());
            ins.ExecuteNonQuery();
            return id;
        }

        /// <summary>Random patient number that is guaranteed unused (no UNIQUE-constraint collisions).</summary>
        private static string NewPatientNumber(NpgsqlConnection c, NpgsqlTransaction tx)
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                var number = $"P-{System.Security.Cryptography.RandomNumberGenerator.GetInt32(100000, 1000000)}";
                using var cmd = new NpgsqlCommand("SELECT COUNT(*) FROM Patients WHERE PatientNumber = @N", c, tx);
                cmd.Parameters.AddWithValue("@N", number);
                if (Convert.ToInt32(cmd.ExecuteScalar()) == 0) return number;
            }
            throw new InvalidOperationException("Could not generate a unique patient number.");
        }

        private static string InsertUser(NpgsqlConnection c, NpgsqlTransaction tx, string email, string password,
                                         string? firstName, string? lastName, string? phone)
        {
            var userId = Guid.NewGuid().ToString();
            using var cmd = new NpgsqlCommand(@"
                INSERT INTO AspNetUsers (Id, Email, NormalizedEmail, UserName, NormalizedUserName, PasswordHash,
                                         SecurityStamp, IsActive, FirstName, LastName, PhoneNumber)
                VALUES (@Id, @Email, @Norm, @Email, @Norm, @Hash, @Stamp, TRUE, @First, @Last, @Phone)", c, tx);
            cmd.Parameters.AddWithValue("@Id", userId);
            cmd.Parameters.AddWithValue("@Email", email);
            cmd.Parameters.AddWithValue("@Norm", email.ToUpperInvariant());
            cmd.Parameters.AddWithValue("@Hash", PasswordHelper.Hash(password));
            cmd.Parameters.AddWithValue("@Stamp", Guid.NewGuid().ToString());
            cmd.Parameters.Add(Txt("@First", firstName));
            cmd.Parameters.Add(Txt("@Last", lastName));
            cmd.Parameters.AddWithValue("@Phone", phone ?? "");
            cmd.ExecuteNonQuery();
            return userId;
        }

        private static void LinkRole(NpgsqlConnection c, NpgsqlTransaction tx, string userId, string roleId)
        {
            using var cmd = new NpgsqlCommand("INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (@U, @R)", c, tx);
            cmd.Parameters.AddWithValue("@U", userId);
            cmd.Parameters.AddWithValue("@R", roleId);
            cmd.ExecuteNonQuery();
        }

        private static NpgsqlParameter DateParam(string name, DateTime value) =>
            new(name, NpgsqlDbType.Date) { Value = value.Date };

        public bool RegisterUser(string email, string password, string role, string firstName, string lastName, string phone)
        {
            using var c = Open();
            using var tx = c.BeginTransaction();
            try
            {
                using (var check = new NpgsqlCommand("SELECT COUNT(*) FROM AspNetUsers WHERE NormalizedEmail = @Email", c, tx))
                {
                    check.Parameters.AddWithValue("@Email", email.Trim().ToUpperInvariant());
                    if (Convert.ToInt32(check.ExecuteScalar()) > 0) { tx.Rollback(); return false; }
                }

                var userId = InsertUser(c, tx, email, password, firstName, lastName, phone);
                LinkRole(c, tx, userId, EnsureRole(c, tx, role));

                if (role == "Patient")
                {
                    using var cmd = new NpgsqlCommand(@"
                        INSERT INTO Patients (UserId, PatientNumber, DateOfBirth, PhoneNumber, Allergies)
                        VALUES (@UserId, @PatientNumber, DATE '1990-01-01', @Phone, 'None')", c, tx);
                    cmd.Parameters.AddWithValue("@UserId", userId);
                    cmd.Parameters.AddWithValue("@PatientNumber", NewPatientNumber(c, tx));
                    cmd.Parameters.AddWithValue("@Phone", phone ?? "");
                    cmd.ExecuteNonQuery();
                }
                else if (role == "Doctor")
                {
                    using var cmd = new NpgsqlCommand(@"
                        INSERT INTO Doctors (UserId, Specialization, IsActive)
                        VALUES (@UserId, 'General Practice', TRUE)", c, tx);
                    cmd.Parameters.AddWithValue("@UserId", userId);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();
                TryLog(null, "Account Created", "User", email, $"Role: {role}");
                return true;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                SafeRollback(tx);
                return false;
            }
            catch
            {
                SafeRollback(tx);
                throw;
            }
        }

        /// <summary>
        /// Creates a patient account using the password and personal details supplied by the patient
        /// during app registration. Returns false if the email is already registered.
        /// </summary>
        public bool RegisterPatientAccount(
            string firstName, string lastName, string email, string password,
            string phone, DateTime dob, string allergies, out string userId)
        {
            userId = string.Empty;

            using var c = Open();
            using var tx = c.BeginTransaction();

            try
            {
                using (var check = new NpgsqlCommand(
                    "SELECT COUNT(*) FROM AspNetUsers WHERE NormalizedEmail = @Email", c, tx))
                {
                    check.Parameters.AddWithValue("@Email", email.Trim().ToUpperInvariant());
                    if (Convert.ToInt32(check.ExecuteScalar()) > 0)
                    {
                        tx.Rollback();
                        return false;
                    }
                }

                userId = InsertUser(c, tx, email.Trim(), password, firstName.Trim(), lastName.Trim(), phone.Trim());
                LinkRole(c, tx, userId, EnsureRole(c, tx, "Patient"));

                using (var cmd = new NpgsqlCommand(@"
                    INSERT INTO Patients (UserId, PatientNumber, DateOfBirth, PhoneNumber, Allergies)
                    VALUES (@UserId, @PatientNumber, @DOB, @Phone, @Allergies)", c, tx))
                {
                    cmd.Parameters.AddWithValue("@UserId", userId);
                    cmd.Parameters.AddWithValue("@PatientNumber", NewPatientNumber(c, tx));
                    cmd.Parameters.Add(DateParam("@DOB", dob));
                    cmd.Parameters.Add(Txt("@Phone", string.IsNullOrWhiteSpace(phone) ? null : phone.Trim()));
                    cmd.Parameters.AddWithValue("@Allergies", string.IsNullOrWhiteSpace(allergies) ? "None" : allergies.Trim());
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();

                TryLog(userId, "Account Created", "User", email, "Patient registered through the mobile application.");
                return true;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                SafeRollback(tx);
                userId = string.Empty;
                return false;
            }
            catch
            {
                SafeRollback(tx);
                userId = string.Empty;
                throw;
            }
        }

        /// <summary>
        /// Registers a patient with a random temporary password.
        /// Returns that password so reception can hand it to the patient.
        /// </summary>
        public string RegisterPatient(string firstName, string lastName, string email, string phone, DateTime dob, string allergies)
        {
            var tempPassword = PasswordHelper.GenerateTemporaryPassword();

            using var c = Open();
            using var tx = c.BeginTransaction();
            try
            {
                using (var check = new NpgsqlCommand(
                    "SELECT COUNT(*) FROM AspNetUsers WHERE NormalizedEmail = @Email", c, tx))
                {
                    check.Parameters.AddWithValue("@Email", email.Trim().ToUpperInvariant());
                    if (Convert.ToInt32(check.ExecuteScalar()) > 0)
                        throw new InvalidOperationException("A user with this email address already exists.");
                }

                var userId = InsertUser(c, tx, email, tempPassword, firstName, lastName, phone);
                LinkRole(c, tx, userId, EnsureRole(c, tx, "Patient"));

                using var cmd = new NpgsqlCommand(@"
                    INSERT INTO Patients (UserId, PatientNumber, DateOfBirth, PhoneNumber, Allergies)
                    VALUES (@UserId, @PatientNumber, @DOB, @Phone, @Allergies)", c, tx);
                cmd.Parameters.AddWithValue("@UserId", userId);
                cmd.Parameters.AddWithValue("@PatientNumber", NewPatientNumber(c, tx));
                cmd.Parameters.Add(DateParam("@DOB", dob));
                cmd.Parameters.AddWithValue("@Phone", phone ?? "");
                cmd.Parameters.AddWithValue("@Allergies", string.IsNullOrWhiteSpace(allergies) ? "None" : allergies);
                cmd.ExecuteNonQuery();

                tx.Commit();
                return tempPassword;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                SafeRollback(tx);
                throw new InvalidOperationException("A user with this email address already exists.");
            }
            catch
            {
                SafeRollback(tx);
                throw;
            }
        }

        // =====================================================================
        //  RECEPTION
        // =====================================================================

        public bool EmailExists(string email)
            => Convert.ToInt32(ExecuteScalar("SELECT COUNT(*) FROM AspNetUsers WHERE lower(Email) = lower(@E)",
                new NpgsqlParameter("@E", email))) > 0;

        public int CountPatientsRegisteredOn(DateTime date)
        {
            var (from, to) = Span(date, date.AddDays(1));
            return Convert.ToInt32(ExecuteScalar(
                "SELECT COUNT(*) FROM Patients WHERE CreatedAt >= @From AND CreatedAt < @To",
                Ts("@From", from), Ts("@To", to)));
        }

        /// <summary>
        /// Makes bookings for the same doctor / same patient wait in line, so two people cannot grab the
        /// same slot at the same moment. (This replaces SQL Server's UPDLOCK/HOLDLOCK.)
        /// The locks let go by themselves when the transaction ends.
        /// </summary>
        private static void LockForBooking(NpgsqlConnection c, NpgsqlTransaction tx, int doctorId, int patientId)
        {
            using (var d = new NpgsqlCommand("SELECT pg_advisory_xact_lock(1, @Id)", c, tx))
            {
                d.Parameters.Add(Int("@Id", doctorId));
                d.ExecuteNonQuery();
            }
            using (var p = new NpgsqlCommand("SELECT pg_advisory_xact_lock(2, @Id)", c, tx))
            {
                p.Parameters.Add(Int("@Id", patientId));
                p.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// Books a 30 minute appointment unless the doctor or the patient already has one that overlaps.
        /// Returns the new id, or null when there is a clash.
        /// </summary>
        public int? TryBookAppointment(int patientId, int doctorId, DateTime startTime, string reason)
        {
            using var c = Open();
            using var tx = c.BeginTransaction();

            var start = FromClinicTime(startTime);
            var end = start.AddMinutes(30);

            LockForBooking(c, tx, doctorId, patientId);
            if (HasClash(c, tx, patientId, doctorId, start, end, 0)) return null;

            using var cmd = new NpgsqlCommand(@"
                INSERT INTO Appointments (PatientId, DoctorId, StartTime, EndTime, Status, Reason)
                VALUES (@P, @D, @Start, @End, 'Confirmed', @Reason)
                RETURNING AppointmentId", c, tx);
            cmd.Parameters.AddWithValue("@P", patientId);
            cmd.Parameters.AddWithValue("@D", doctorId);
            cmd.Parameters.Add(Ts("@Start", start));
            cmd.Parameters.Add(Ts("@End", end));
            cmd.Parameters.Add(Txt("@Reason", string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()));
            var id = Convert.ToInt32(cmd.ExecuteScalar());

            tx.Commit();
            return id;
        }

        /// <summary>Moves an open appointment to a new time. Returns false if it cannot be moved or the slot is taken.</summary>
        public bool TryRescheduleAppointment(int appointmentId, DateTime newStart)
        {
            using var c = Open();
            using var tx = c.BeginTransaction();

            int patientId, doctorId;
            using (var find = new NpgsqlCommand(@"
                SELECT PatientId, DoctorId FROM Appointments
                WHERE AppointmentId = @Id AND Status IN ('Requested', 'Confirmed', 'CheckedIn', 'NoShow')
                FOR UPDATE", c, tx))
            {
                find.Parameters.AddWithValue("@Id", appointmentId);
                using var r = find.ExecuteReader();
                if (!r.Read()) return false;
                patientId = r.GetInt32(0);
                doctorId = r.GetInt32(1);
            }

            var start = FromClinicTime(newStart);
            var end = start.AddMinutes(30);

            LockForBooking(c, tx, doctorId, patientId);
            if (HasClash(c, tx, patientId, doctorId, start, end, appointmentId)) return false;

            using var cmd = new NpgsqlCommand(@"
                UPDATE Appointments
                SET StartTime = @Start, EndTime = @End, Status = 'Confirmed', CheckedInAt = NULL
                WHERE AppointmentId = @Id", c, tx);
            cmd.Parameters.Add(Ts("@Start", start));
            cmd.Parameters.Add(Ts("@End", end));
            cmd.Parameters.AddWithValue("@Id", appointmentId);
            cmd.ExecuteNonQuery();

            tx.Commit();
            return true;
        }

        private static bool HasClash(NpgsqlConnection c, NpgsqlTransaction tx, int patientId, int doctorId,
                                     DateTimeOffset start, DateTimeOffset end, int ignoreAppointmentId)
        {
            using var cmd = new NpgsqlCommand(@"
                SELECT COUNT(*) FROM Appointments
                WHERE (DoctorId = @D OR PatientId = @P)
                  AND AppointmentId <> @Ignore
                  AND Status NOT IN ('Cancelled', 'NoShow')
                  AND StartTime < @End AND EndTime > @Start", c, tx);
            cmd.Parameters.AddWithValue("@D", doctorId);
            cmd.Parameters.AddWithValue("@P", patientId);
            cmd.Parameters.AddWithValue("@Ignore", ignoreAppointmentId);
            cmd.Parameters.Add(Ts("@Start", start));
            cmd.Parameters.Add(Ts("@End", end));
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }

        /// <summary>
        /// Status changes reception is allowed to make. Check-in only works on the day of the appointment,
        /// and a no-show only after its start time.
        /// </summary>
        public bool TryReceptionStatusChange(int appointmentId, string newStatus)
        {
            string condition;
            bool needsDayRange = false;
            switch (newStatus)
            {
                case "CheckedIn":
                    condition = "Status IN ('Requested', 'Confirmed') AND StartTime >= @From AND StartTime < @To";
                    needsDayRange = true;
                    break;
                case "Confirmed":
                    condition = "Status IN ('Requested', 'CheckedIn')";
                    break;
                case "Cancelled":
                    condition = "Status IN ('Requested', 'Confirmed', 'CheckedIn')";
                    break;
                case "NoShow":
                    condition = "Status IN ('Requested', 'Confirmed') AND StartTime <= now()";
                    break;
                default:
                    return false;
            }

            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                UPDATE Appointments
                SET Status = @Status,
                    CheckedInAt = CASE WHEN @Status = 'CheckedIn' THEN now()
                                       WHEN @Status = 'Confirmed' THEN NULL
                                       ELSE CheckedInAt END
                WHERE AppointmentId = @Id AND " + condition, c);
            cmd.Parameters.Add(Txt("@Status", newStatus));
            cmd.Parameters.AddWithValue("@Id", appointmentId);
            if (needsDayRange)
            {
                var (from, to) = Span(ClinicToday, ClinicToday.AddDays(1));
                cmd.Parameters.Add(Ts("@From", from));
                cmd.Parameters.Add(Ts("@To", to));
            }
            return cmd.ExecuteNonQuery() > 0;
        }

        // =====================================================================
        //  NOTIFICATIONS
        // =====================================================================
        public List<NotificationViewModel> GetNotificationsByEmail(string email)
        {
            var list = new List<NotificationViewModel>();
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT n.NotificationId, n.Title, n.Message, n.Type, n.CreatedAt, n.ReadAt, su.Email AS SenderEmail
                FROM Notifications n
                LEFT JOIN AspNetUsers ru ON n.ReceiverUserId = ru.Id
                LEFT JOIN AspNetUsers uu ON n.UserId = uu.Id
                LEFT JOIN AspNetUsers su ON n.SenderUserId = su.Id
                WHERE lower(trim(ru.Email)) = lower(trim(@Email)) OR lower(trim(uu.Email)) = lower(trim(@Email))
                ORDER BY n.CreatedAt DESC", c);
            cmd.Parameters.AddWithValue("@Email", email);

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var senderEmail = r["SenderEmail"] as string;
                list.Add(new NotificationViewModel
                {
                    NotificationId = Convert.ToInt32(r["NotificationId"]),
                    Title = r["Title"].ToString()!,
                    Message = r["Message"].ToString()!,
                    Type = r["Type"].ToString()!,
                    CreatedAt = ReadTs(r, "CreatedAt"),
                    IsRead = r["ReadAt"] != DBNull.Value,
                    SenderName = senderEmail == null ? "System" : NameHelper.Display(null, null, senderEmail, "System")
                });
            }
            return list;
        }

        /// <summary>Marks one notification read, but only if it belongs to the given user.</summary>
        public bool MarkNotificationAsRead(int notificationId, string userEmail)
        {
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                UPDATE Notifications SET ReadAt = now()
                WHERE NotificationId = @Id AND ReadAt IS NULL
                  AND EXISTS (SELECT 1 FROM AspNetUsers u
                              WHERE lower(u.Email) = lower(@Email)
                                AND (u.Id = Notifications.ReceiverUserId OR u.Id = Notifications.UserId))", c);
            cmd.Parameters.AddWithValue("@Id", notificationId);
            cmd.Parameters.AddWithValue("@Email", userEmail);
            return cmd.ExecuteNonQuery() > 0;
        }

        [Obsolete("Does not check who owns the notification. Use MarkNotificationAsRead(id, userEmail).")]
        public void MarkNotificationAsRead(int notificationId)
        {
            using var c = Open();
            using var cmd = new NpgsqlCommand("UPDATE Notifications SET ReadAt = now() WHERE NotificationId = @Id", c);
            cmd.Parameters.AddWithValue("@Id", notificationId);
            cmd.ExecuteNonQuery();
        }

        public void MarkAllNotificationsAsReadByEmail(string email)
        {
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                UPDATE Notifications SET ReadAt = now()
                WHERE ReadAt IS NULL
                  AND EXISTS (SELECT 1 FROM AspNetUsers u
                              WHERE lower(u.Email) = lower(@Email)
                                AND (u.Id = Notifications.ReceiverUserId OR u.Id = Notifications.UserId))", c);
            cmd.Parameters.AddWithValue("@Email", email);
            cmd.ExecuteNonQuery();
        }

        public List<NotificationViewModel> GetSentNotifications(string senderEmail)
        {
            var list = new List<NotificationViewModel>();
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT n.NotificationId, n.Title, n.Message, n.Type, n.CreatedAt, n.ReadAt,
                       ru.FirstName, ru.LastName, ru.Email AS ReceiverEmail
                FROM Notifications n
                INNER JOIN AspNetUsers su ON n.SenderUserId = su.Id
                INNER JOIN AspNetUsers ru ON n.ReceiverUserId = ru.Id
                WHERE lower(su.Email) = lower(@SenderEmail)
                ORDER BY n.CreatedAt DESC", c);
            cmd.Parameters.AddWithValue("@SenderEmail", senderEmail);

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new NotificationViewModel
                {
                    NotificationId = Convert.ToInt32(r["NotificationId"]),
                    Title = r["Title"].ToString()!,
                    Message = r["Message"].ToString()!,
                    Type = r["Type"].ToString()!,
                    CreatedAt = ReadTs(r, "CreatedAt"),
                    IsRead = r["ReadAt"] != DBNull.Value,
                    ReceiverName = NameHelper.Doctor(r["FirstName"] as string, r["LastName"] as string, r["ReceiverEmail"] as string)
                });
            }
            return list;
        }

        public void SendNotification(string senderEmail, string receiverUserId, string title, string message, string type)
        {
            var senderId = GetUserIdByEmail(senderEmail);
            if (string.IsNullOrEmpty(senderId)) return;

            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                INSERT INTO Notifications (UserId, SenderUserId, ReceiverUserId, Title, Message, Type, CreatedAt)
                VALUES (@UserId, @Sender, @Receiver, @Title, @Message, @Type, now())", c);
            cmd.Parameters.AddWithValue("@UserId", receiverUserId);
            cmd.Parameters.AddWithValue("@Sender", senderId);
            cmd.Parameters.AddWithValue("@Receiver", receiverUserId);
            cmd.Parameters.AddWithValue("@Title", title);
            cmd.Parameters.AddWithValue("@Message", message);
            cmd.Parameters.AddWithValue("@Type", type);
            cmd.ExecuteNonQuery();
        }

        // =====================================================================
        //  AUDIT, SETTINGS
        // =====================================================================
        public List<AuditLogViewModel> GetAuditLogs()
        {
            var list = new List<AuditLogViewModel>();
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT a.AuditLogId, a.Action, a.EntityType, a.EntityId, a.Timestamp,
                       u.FirstName, u.LastName, u.Email AS UserEmail
                FROM AuditLogs a
                LEFT JOIN AspNetUsers u ON a.UserId = u.Id
                ORDER BY a.Timestamp DESC", c);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(ReadAuditRow(r));
            }
            return list;
        }

        /// <summary>Filtered audit entries, newest first. Pass pageSize 0 to get every match (used for export).</summary>
        public (List<AuditEntryViewModel> Items, int Total) SearchAuditLogs(AuditFilter filter, int pageNumber, int pageSize)
        {
            var where = new StringBuilder(" WHERE 1 = 1");
            var values = new List<NpgsqlParameter>();

            void Add(string clause, NpgsqlParameter parameter)
            {
                where.Append(clause);
                values.Add(parameter);
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
                Add(" AND (a.Action ILIKE @S OR a.Details ILIKE @S OR a.EntityId ILIKE @S OR u.Email ILIKE @S OR CONCAT(u.FirstName, ' ', u.LastName) ILIKE @S)",
                    Txt("@S", $"%{filter.Search.Trim()}%"));
            if (filter.Actor == "system") where.Append(" AND a.UserId IS NULL");
            else if (!string.IsNullOrEmpty(filter.Actor)) Add(" AND a.UserId = @Actor", Txt("@Actor", filter.Actor));
            if (!string.IsNullOrEmpty(filter.ActionName)) Add(" AND a.Action = @Action", Txt("@Action", filter.ActionName));
            if (!string.IsNullOrEmpty(filter.EntityType)) Add(" AND a.EntityType = @Type", Txt("@Type", filter.EntityType));
            if (filter.From.HasValue) Add(" AND a.Timestamp >= @From", Ts("@From", FromClinicTime(filter.From.Value.Date)));
            if (filter.To.HasValue && filter.To.Value < DateTime.MaxValue.AddDays(-1))
                Add(" AND a.Timestamp < @To", Ts("@To", FromClinicTime(filter.To.Value.Date.AddDays(1))));

            const string source = " FROM AuditLogs a LEFT JOIN AspNetUsers u ON a.UserId = u.Id";

            using var c = Open();
            int total;
            using (var count = new NpgsqlCommand("SELECT COUNT(*)" + source + where, c))
            {
                foreach (var v in values) count.Parameters.Add(v.Clone());
                total = Convert.ToInt32(count.ExecuteScalar());
            }

            var sql = "SELECT a.AuditLogId, a.Action, a.EntityType, a.EntityId, a.Details, a.Timestamp, u.FirstName, u.LastName, u.Email AS UserEmail"
                      + source + where + " ORDER BY a.Timestamp DESC, a.AuditLogId DESC";
            if (pageSize > 0) sql += " LIMIT @Take OFFSET @Skip";

            var items = new List<AuditEntryViewModel>();
            using var cmd = new NpgsqlCommand(sql, c);
            foreach (var v in values) cmd.Parameters.Add(v.Clone());
            if (pageSize > 0)
            {
                cmd.Parameters.AddWithValue("@Skip", (Math.Max(1, pageNumber) - 1) * pageSize);
                cmd.Parameters.AddWithValue("@Take", pageSize);
            }

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var row = ReadAuditRow(r);
                items.Add(new AuditEntryViewModel
                {
                    UserName = row.UserName,
                    Action = row.Action,
                    EntityType = row.EntityType,
                    EntityId = row.EntityId,
                    Details = r["Details"] as string ?? "",
                    Timestamp = row.Timestamp
                });
            }
            return (items, total);
        }

        public List<SelectListItem> GetAuditActors() => AuditOptions(@"
            SELECT DISTINCT u.Id AS Value, u.Email AS Text
            FROM AuditLogs a INNER JOIN AspNetUsers u ON a.UserId = u.Id ORDER BY u.Email");

        public List<SelectListItem> GetAuditActions() => AuditOptions(
            "SELECT DISTINCT Action AS Value, Action AS Text FROM AuditLogs ORDER BY Action");

        public List<SelectListItem> GetAuditEntityTypes() => AuditOptions(
            "SELECT DISTINCT EntityType AS Value, EntityType AS Text FROM AuditLogs ORDER BY EntityType");

        private List<SelectListItem> AuditOptions(string sql)
        {
            var list = new List<SelectListItem>();
            using var c = Open();
            using var cmd = new NpgsqlCommand(sql, c);
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(new SelectListItem { Value = r["Value"].ToString(), Text = r["Text"].ToString()! });
            return list;
        }

        private static AuditLogViewModel ReadAuditRow(NpgsqlDataReader r) => new()
        {
            AuditLogId = Convert.ToInt32(r["AuditLogId"]),
            UserName = r["UserEmail"] == DBNull.Value
                ? "System"
                : NameHelper.Display(r["FirstName"] as string, r["LastName"] as string, r["UserEmail"] as string, "System"),
            Action = r["Action"].ToString()!,
            EntityType = r["EntityType"].ToString()!,
            EntityId = r["EntityId"].ToString()!,
            Timestamp = ReadTs(r, "Timestamp")
        };

        public Dictionary<string, string> GetSettings()
        {
            var settings = new Dictionary<string, string>();
            using var c = Open();
            using var cmd = new NpgsqlCommand("SELECT SettingKey, SettingValue FROM SystemSettings", c);
            using var r = cmd.ExecuteReader();
            while (r.Read()) settings[r["SettingKey"].ToString()!] = r["SettingValue"].ToString()!;
            return settings;
        }

        public void SaveSettings(Dictionary<string, string> settings)
        {
            using var c = Open();
            using var tx = c.BeginTransaction();
            try
            {
                foreach (var kvp in settings)
                {
                    using var cmd = new NpgsqlCommand(@"
                        INSERT INTO SystemSettings (SettingKey, SettingValue) VALUES (@Key, @Value)
                        ON CONFLICT (SettingKey) DO UPDATE SET SettingValue = EXCLUDED.SettingValue", c, tx);
                    cmd.Parameters.AddWithValue("@Key", kvp.Key);
                    cmd.Parameters.AddWithValue("@Value", kvp.Value);
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
            catch
            {
                SafeRollback(tx);
                throw;
            }
        }

        // =====================================================================
        //  REPORTS
        // =====================================================================
        public List<int> GetAppointmentsLast7Days(out List<string> labels)
            => GetAppointmentsByDateRange(ClinicToday.AddDays(-6), ClinicToday, out labels);

        /// <summary>Counts per day (inclusive range). Keyed by real date, so ranges over 7 days no longer merge.</summary>
        public List<int> GetAppointmentsByDateRange(DateTime startDate, DateTime endDate, out List<string> labels)
        {
            labels = new List<string>();
            var counts = new List<int>();
            var (from, to) = Span(startDate, endDate.AddDays(1));

            var data = new Dictionary<DateTime, int>();
            using (var c = Open())
            using (var cmd = new NpgsqlCommand($@"
                SELECT CAST(StartTime AT TIME ZONE '{ClinicZoneSql}' AS DATE) AS ApptDate, COUNT(*) AS ApptCount
                FROM Appointments
                WHERE StartTime >= @Start AND StartTime < @End
                GROUP BY 1", c))
            {
                cmd.Parameters.Add(Ts("@Start", from));
                cmd.Parameters.Add(Ts("@End", to));
                using var r = cmd.ExecuteReader();
                while (r.Read())
                    data[Convert.ToDateTime(r["ApptDate"]).Date] = Convert.ToInt32(r["ApptCount"]);
            }

            bool shortRange = (endDate.Date - startDate.Date).TotalDays < 7;
            for (var d = startDate.Date; d <= endDate.Date; d = d.AddDays(1))
            {
                labels.Add(d.ToString(shortRange ? "ddd" : "dd MMM"));
                counts.Add(data.GetValueOrDefault(d));
            }
            return counts;
        }

        public (int Total, int Completed, int Cancelled, int NoShow) GetAppointmentOutcomes()
            => QueryOutcomes(null, null);

        public (int Total, int Completed, int Cancelled, int NoShow) GetAppointmentOutcomes(DateTime startDate, DateTime endDate)
            => QueryOutcomes(startDate, endDate);

        private (int, int, int, int) QueryOutcomes(DateTime? start, DateTime? end)
        {
            var sql = @"
                SELECT COUNT(*) AS Total,
                    SUM(CASE WHEN Status = 'Completed' THEN 1 ELSE 0 END) AS Completed,
                    SUM(CASE WHEN Status = 'Cancelled' THEN 1 ELSE 0 END) AS Cancelled,
                    SUM(CASE WHEN Status = 'NoShow' THEN 1 ELSE 0 END) AS NoShow
                FROM Appointments"
                + (start.HasValue && end.HasValue ? " WHERE StartTime >= @Start AND StartTime < @End" : "");

            using var c = Open();
            using var cmd = new NpgsqlCommand(sql, c);
            if (start.HasValue && end.HasValue)
            {
                var (from, to) = Span(start.Value, end.Value.AddDays(1));
                cmd.Parameters.Add(Ts("@Start", from));
                cmd.Parameters.Add(Ts("@End", to));
            }

            using var r = cmd.ExecuteReader();
            if (!r.Read()) return (0, 0, 0, 0);

            static int N(object v) => v == DBNull.Value ? 0 : Convert.ToInt32(v);
            return (N(r["Total"]), N(r["Completed"]), N(r["Cancelled"]), N(r["NoShow"]));
        }

        public List<DoctorWorkload> GetDoctorWorkloads() => QueryWorkloads(null, null);

        public List<DoctorWorkload> GetDoctorWorkloads(DateTime startDate, DateTime endDate)
            => QueryWorkloads(startDate, endDate);

        private List<DoctorWorkload> QueryWorkloads(DateTime? start, DateTime? end)
        {
            var sql = @"
                SELECT u.FirstName, u.LastName, u.Email, COUNT(a.AppointmentId) AS ApptCount
                FROM Appointments a
                INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                INNER JOIN AspNetUsers u ON d.UserId = u.Id
                WHERE a.Status = 'Completed'"
                + (start.HasValue && end.HasValue ? " AND a.StartTime >= @Start AND a.StartTime < @End" : "")
                + " GROUP BY u.FirstName, u.LastName, u.Email ORDER BY ApptCount DESC";

            var temp = new List<(string Name, int Count)>();
            using (var c = Open())
            using (var cmd = new NpgsqlCommand(sql, c))
            {
                if (start.HasValue && end.HasValue)
                {
                    var (from, to) = Span(start.Value, end.Value.AddDays(1));
                    cmd.Parameters.Add(Ts("@Start", from));
                    cmd.Parameters.Add(Ts("@End", to));
                }
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    temp.Add((NameHelper.Doctor(r["FirstName"] as string, r["LastName"] as string, r["Email"] as string),
                              Convert.ToInt32(r["ApptCount"])));
                }
            }

            int max = Math.Max(1, temp.Count == 0 ? 1 : temp.Max(t => t.Count));
            return temp.Select(t => new DoctorWorkload
            {
                DoctorName = t.Name,
                Count = t.Count,
                Percentage = (int)((double)t.Count / max * 100)
            }).ToList();
        }

        // =====================================================================
        //  STAFF & ADMIN DASHBOARD
        // =====================================================================
        public List<StaffViewModel> GetStaff()
        {
            var list = new List<StaffViewModel>();
            using var c = Open();
            using var cmd = new NpgsqlCommand(@"
                SELECT u.Id, u.Email, u.FirstName, u.LastName, u.PhoneNumber, u.IsActive, r.Name AS Role
                FROM AspNetUsers u
                LEFT JOIN AspNetUserRoles ur ON u.Id = ur.UserId
                LEFT JOIN AspNetRoles r ON ur.RoleId = r.Id
                ORDER BY u.FirstName, u.LastName", c);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var email = r["Email"].ToString()!;
                var fullName = NameHelper.Display(r["FirstName"] as string, r["LastName"] as string, email, "User");
                list.Add(new StaffViewModel
                {
                    Id = r["Id"].ToString()!,
                    FullName = fullName,
                    Email = email,
                    PhoneNumber = r["PhoneNumber"] as string is { Length: > 0 } ph ? ph : "N/A",
                    Role = r["Role"] as string ?? "User",
                    IsActive = Convert.ToBoolean(r["IsActive"]),
                    Initials = NameHelper.Initials(fullName)
                });
            }
            return list;
        }

        public AdminDashboardViewModel GetAdminDashboardData()
        {
            var model = new AdminDashboardViewModel();
            using var c = Open();

            using (var cmd = new NpgsqlCommand(@"
                SELECT
                    (SELECT COUNT(*) FROM Patients) AS TotalPatients,
                    (SELECT COUNT(*) FROM Appointments) AS TotalAppointments,
                    (SELECT COUNT(DISTINCT u.Id) FROM AspNetUsers u
                      INNER JOIN AspNetUserRoles ur ON u.Id = ur.UserId
                      INNER JOIN AspNetRoles r ON ur.RoleId = r.Id
                      WHERE u.IsActive = TRUE AND r.Name <> 'Patient') AS ActiveStaff,
                    (SELECT COUNT(*) FROM Appointments WHERE Status = 'Completed') AS CompletedAppointments", c))
            using (var r = cmd.ExecuteReader())
            {
                if (r.Read())
                {
                    model.TotalPatients = Convert.ToInt32(r["TotalPatients"]);
                    model.TotalAppointments = Convert.ToInt32(r["TotalAppointments"]);
                    model.ActiveStaff = Convert.ToInt32(r["ActiveStaff"]);
                    model.CompletedAppointments = Convert.ToInt32(r["CompletedAppointments"]);
                }
            }

            using (var cmd = new NpgsqlCommand(@"
                SELECT a.AuditLogId, a.Action, a.EntityType, a.EntityId, a.Timestamp,
                       u.FirstName, u.LastName, u.Email AS UserEmail
                FROM AuditLogs a
                LEFT JOIN AspNetUsers u ON a.UserId = u.Id
                ORDER BY a.Timestamp DESC
                LIMIT 5", c))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read()) model.RecentActivity.Add(ReadAuditRow(r));
            }

            model.TopDoctors = GetDoctorWorkloads(ClinicToday.AddDays(-30), ClinicToday).Take(4).ToList();
            return model;
        }

        public void ToggleUserStatus(string userId, bool isActive)
        {
            using var c = Open();
            using var cmd = new NpgsqlCommand("UPDATE AspNetUsers SET IsActive = @IsActive WHERE Id = @Id", c);
            cmd.Parameters.AddWithValue("@IsActive", isActive);
            cmd.Parameters.AddWithValue("@Id", userId);
            cmd.ExecuteNonQuery();
        }

        // =====================================================================
        //  LOW-LEVEL
        // =====================================================================

        /// <summary>Always pass user input as parameters, never concatenate it into the SQL.</summary>
        public object? ExecuteScalar(string sql, params NpgsqlParameter[] parameters)
        {
            using var c = Open();
            using var command = new NpgsqlCommand(sql, c);
            if (parameters.Length > 0) command.Parameters.AddRange(parameters);
            var result = command.ExecuteScalar();
            return result is DBNull ? null : result;
        }
    }
}