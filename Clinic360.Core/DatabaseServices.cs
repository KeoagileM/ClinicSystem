using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using Clinic360.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Clinic360.Services
{
    // "partial": the medication list code lives in DatabaseService.Medications.cs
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
        //  STARTUP: LocalDB instance + database + schema
        // =====================================================================
        public DatabaseService(IConfiguration configuration)
        {
            var builder = new SqlConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection"));
            bool isLocalDb = builder.DataSource.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase);

            var masterBuilder = new SqlConnectionStringBuilder(builder.ConnectionString) { InitialCatalog = "master" };
            if (isLocalDb) masterBuilder.TrustServerCertificate = true;
            string masterConnectionString = masterBuilder.ConnectionString;

            // 1. Ensure the LocalDB instance exists (development only)
            if (isLocalDb)
            {
                string instanceName = builder.DataSource.Contains('\\')
                    ? builder.DataSource.Substring(builder.DataSource.IndexOf('\\') + 1)
                    : builder.DataSource;

                try
                {
                    using var conn = new SqlConnection(masterConnectionString);
                    conn.Open();
                }
                catch (SqlException)
                {
                    Console.WriteLine($"Creating LocalDB instance {instanceName}...");
                    var processInfo = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "sqllocaldb",
                        Arguments = $"create \"{instanceName}\" -s",
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using var process = System.Diagnostics.Process.Start(processInfo);
                    process?.WaitForExit();
                    System.Threading.Thread.Sleep(2000);
                }
            }

            // 2. Create the database (parameterised check, escaped identifier)
            string targetDatabase = builder.InitialCatalog;
            try
            {
                using var masterConn = new SqlConnection(masterConnectionString);
                masterConn.Open();

                using var check = new SqlCommand("SELECT DB_ID(@name)", masterConn);
                check.Parameters.AddWithValue("@name", targetDatabase);
                var exists = check.ExecuteScalar();

                if (exists is null or DBNull)
                {
                    var safeName = targetDatabase.Replace("]", "]]");
                    using var create = new SqlCommand($"CREATE DATABASE [{safeName}]", masterConn);
                    create.ExecuteNonQuery();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error creating database: {ex.Message}");
                throw;
            }

            // 3. Main connection string + schema
            _connectionString = builder.ConnectionString;
            CreateTables();
        }

        private SqlConnection Open()
        {
            var c = new SqlConnection(_connectionString);
            c.Open();
            return c;
        }

        private static object Db(object? value) => value ?? DBNull.Value;

        private static (DateTimeOffset From, DateTimeOffset To) Span(DateTime from, DateTime toExclusive) =>
            (new DateTimeOffset(from.Date), new DateTimeOffset(toExclusive.Date));

        private static string GenerateDoctorColor(int doctorId)
        {
            int index = (doctorId - 1) % DoctorPalette.Length;
            if (index < 0) index = Math.Abs(index);
            return DoctorPalette[index];
        }

        // =====================================================================
        //  SCHEMA
        // =====================================================================
        private void CreateTables()
        {
            using var connection = Open();

            ExecuteNonQuery(connection, @"
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'AspNetUsers' AND xtype = 'U')
                BEGIN
                    CREATE TABLE AspNetUsers (
                        Id NVARCHAR(450) PRIMARY KEY, Email NVARCHAR(256), NormalizedEmail NVARCHAR(256),
                        UserName NVARCHAR(256), NormalizedUserName NVARCHAR(256), PasswordHash NVARCHAR(MAX),
                        SecurityStamp NVARCHAR(MAX), ConcurrencyStamp NVARCHAR(MAX), PhoneNumber NVARCHAR(MAX),
                        PhoneNumberConfirmed BIT NOT NULL DEFAULT 0, EmailConfirmed BIT NOT NULL DEFAULT 0,
                        TwoFactorEnabled BIT NOT NULL DEFAULT 0, LockoutEnd DATETIMEOFFSET, LockoutEnabled BIT NOT NULL DEFAULT 0,
                        AccessFailedCount INT NOT NULL DEFAULT 0, IsActive BIT NOT NULL DEFAULT 1
                    );
                END
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'AspNetRoles' AND xtype = 'U')
                BEGIN
                    CREATE TABLE AspNetRoles (
                        Id NVARCHAR(450) PRIMARY KEY, Name NVARCHAR(256), NormalizedName NVARCHAR(256), ConcurrencyStamp NVARCHAR(MAX)
                    );
                END
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'AspNetUserRoles' AND xtype = 'U')
                BEGIN
                    CREATE TABLE AspNetUserRoles (
                        UserId NVARCHAR(450) NOT NULL, RoleId NVARCHAR(450) NOT NULL,
                        PRIMARY KEY (UserId, RoleId),
                        FOREIGN KEY (UserId) REFERENCES AspNetUsers(Id) ON DELETE CASCADE,
                        FOREIGN KEY (RoleId) REFERENCES AspNetRoles(Id) ON DELETE CASCADE
                    );
                END

                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'Patients' AND xtype = 'U')
                BEGIN
                    CREATE TABLE Patients (
                        PatientId INT PRIMARY KEY IDENTITY(1,1), UserId NVARCHAR(450) NOT NULL,
                        PatientNumber NVARCHAR(20) UNIQUE NOT NULL, DateOfBirth DATE NOT NULL, PhoneNumber NVARCHAR(20),
                        FOREIGN KEY (UserId) REFERENCES AspNetUsers(Id)
                    );
                END
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'Doctors' AND xtype = 'U')
                BEGIN
                    CREATE TABLE Doctors (
                        DoctorId INT PRIMARY KEY IDENTITY(1,1), UserId NVARCHAR(450) UNIQUE NOT NULL,
                        Specialization NVARCHAR(100), IsActive BIT NOT NULL DEFAULT 1,
                        FOREIGN KEY (UserId) REFERENCES AspNetUsers(Id)
                    );
                END
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'DoctorAvailabilities' AND xtype = 'U')
                BEGIN
                    CREATE TABLE DoctorAvailabilities (
                        AvailabilityId INT PRIMARY KEY IDENTITY(1,1), DoctorId INT NOT NULL,
                        DayOfWeek INT NOT NULL, StartTime TIME NOT NULL, EndTime TIME NOT NULL,
                        FOREIGN KEY (DoctorId) REFERENCES Doctors(DoctorId)
                    );
                END

                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'Appointments' AND xtype = 'U')
                BEGIN
                    CREATE TABLE Appointments (
                        AppointmentId INT PRIMARY KEY IDENTITY(1,1), PatientId INT NOT NULL, DoctorId INT NOT NULL,
                        StartTime DATETIMEOFFSET NOT NULL, EndTime DATETIMEOFFSET NOT NULL,
                        Status NVARCHAR(50) NOT NULL DEFAULT 'Requested',
                        Reason NVARCHAR(250) NULL,
                        FOREIGN KEY (PatientId) REFERENCES Patients(PatientId),
                        FOREIGN KEY (DoctorId) REFERENCES Doctors(DoctorId)
                    );
                END

                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'Consultations' AND xtype = 'U')
                BEGIN
                    CREATE TABLE Consultations (
                        ConsultationId INT PRIMARY KEY IDENTITY(1,1), AppointmentId INT UNIQUE NOT NULL,
                        PatientId INT NOT NULL, DoctorId INT NOT NULL, Diagnosis NVARCHAR(1000), CompletedAt DATETIMEOFFSET,
                        FOREIGN KEY (AppointmentId) REFERENCES Appointments(AppointmentId),
                        FOREIGN KEY (PatientId) REFERENCES Patients(PatientId),
                        FOREIGN KEY (DoctorId) REFERENCES Doctors(DoctorId)
                    );
                END
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'Prescriptions' AND xtype = 'U')
                BEGIN
                    CREATE TABLE Prescriptions (
                        PrescriptionId INT PRIMARY KEY IDENTITY(1,1), ConsultationId INT NOT NULL, DoctorId INT NOT NULL,
                        PrescribedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
                        FOREIGN KEY (ConsultationId) REFERENCES Consultations(ConsultationId),
                        FOREIGN KEY (DoctorId) REFERENCES Doctors(DoctorId)
                    );
                END
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'PrescriptionItems' AND xtype = 'U')
                BEGIN
                    CREATE TABLE PrescriptionItems (
                        PrescriptionItemId INT PRIMARY KEY IDENTITY(1,1), PrescriptionId INT NOT NULL,
                        MedicationName NVARCHAR(100) NOT NULL, DosageInstructions NVARCHAR(250), Quantity INT NOT NULL,
                        FOREIGN KEY (PrescriptionId) REFERENCES Prescriptions(PrescriptionId)
                    );
                END

                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'AuditLogs' AND xtype = 'U')
                BEGIN
                    CREATE TABLE AuditLogs (
                        AuditLogId INT PRIMARY KEY IDENTITY(1,1), UserId NVARCHAR(450) NULL,
                        Action NVARCHAR(100) NOT NULL, EntityType NVARCHAR(100) NOT NULL, EntityId NVARCHAR(100) NOT NULL,
                        Timestamp DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
                        FOREIGN KEY (UserId) REFERENCES AspNetUsers(Id)
                    );
                END
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'Notifications' AND xtype = 'U')
                BEGIN
                    CREATE TABLE Notifications (
                        NotificationId INT PRIMARY KEY IDENTITY(1,1), UserId NVARCHAR(450) NOT NULL,
                        Title NVARCHAR(150) NOT NULL, Message NVARCHAR(500) NOT NULL,
                        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
                        FOREIGN KEY (UserId) REFERENCES AspNetUsers(Id)
                    );
                END

                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'SystemSettings' AND xtype = 'U')
                BEGIN
                    CREATE TABLE SystemSettings (
                        SettingKey NVARCHAR(100) PRIMARY KEY,
                        SettingValue NVARCHAR(500) NOT NULL
                    );
                END");

            // Migrations for existing databases
            ExecuteNonQuery(connection, @"
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'SenderUserId') ALTER TABLE Notifications ADD SenderUserId NVARCHAR(450) NULL;
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'ReceiverUserId') ALTER TABLE Notifications ADD ReceiverUserId NVARCHAR(450) NULL;
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'Type') ALTER TABLE Notifications ADD Type NVARCHAR(50) NOT NULL DEFAULT 'General';
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'ReadAt') ALTER TABLE Notifications ADD ReadAt DATETIMEOFFSET NULL;

                IF EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'UserId' AND is_nullable = 0)
                    ALTER TABLE Notifications ALTER COLUMN UserId NVARCHAR(450) NULL;

                -- Audit rows written by the system have no user
                IF EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('AuditLogs') AND name = 'UserId' AND is_nullable = 0)
                    ALTER TABLE AuditLogs ALTER COLUMN UserId NVARCHAR(450) NULL;

                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Patients') AND name = 'Allergies')
                    ALTER TABLE Patients ADD Allergies NVARCHAR(500) NULL;

                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('AspNetUsers') AND name = 'FirstName')
                    ALTER TABLE AspNetUsers ADD FirstName NVARCHAR(100) NULL;
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('AspNetUsers') AND name = 'LastName')
                    ALTER TABLE AspNetUsers ADD LastName NVARCHAR(100) NULL;
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('AspNetUsers') AND name = 'PhoneNumber')
                    ALTER TABLE AspNetUsers ADD PhoneNumber NVARCHAR(20) NULL;

                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Appointments') AND name = 'Reason')
                    ALTER TABLE Appointments ADD Reason NVARCHAR(250) NULL;

                -- Reception: waiting times and new-patient counts (old rows stay NULL)
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Appointments') AND name = 'CheckedInAt')
                    ALTER TABLE Appointments ADD CheckedInAt DATETIMEOFFSET NULL;
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Patients') AND name = 'CreatedAt')
                    ALTER TABLE Patients ADD CreatedAt DATETIMEOFFSET NULL CONSTRAINT DF_Patients_CreatedAt DEFAULT SYSDATETIMEOFFSET();

                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('AuditLogs') AND name = 'Details')
                    ALTER TABLE AuditLogs ADD Details NVARCHAR(500) NULL;

                -- Which exact product was prescribed (from the SA medicine price list); NULL when typed manually
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('PrescriptionItems') AND name = 'NappiCode')
                    ALTER TABLE PrescriptionItems ADD NappiCode NVARCHAR(15) NULL;

                -- Fix schema typo: EndDate -> EndTime
                IF EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('DoctorAvailabilities') AND name = 'EndDate')
                    EXEC sp_rename 'DoctorAvailabilities.EndDate', 'EndTime', 'COLUMN';
            ");

            // Indexes (separate batch: they reference columns added above)
            ExecuteNonQuery(connection, @"
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Appointments_Doctor_Start')
                    CREATE INDEX IX_Appointments_Doctor_Start ON Appointments (DoctorId, StartTime) INCLUDE (Status, PatientId);
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Appointments_Patient')
                    CREATE INDEX IX_Appointments_Patient ON Appointments (PatientId, StartTime);
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Notifications_Receiver')
                    CREATE INDEX IX_Notifications_Receiver ON Notifications (ReceiverUserId, ReadAt);
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Consultations_Patient')
                    CREATE INDEX IX_Consultations_Patient ON Consultations (PatientId, CompletedAt);
            ");

            // Medication list table (defined in DatabaseService.Medications.cs)
            CreateMedicationTable(connection);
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

                using (var cmd = new SqlCommand(@"
                    SELECT a.PatientId, a.DoctorId, u.Id
                    FROM Appointments a WITH (UPDLOCK, ROWLOCK)
                    INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                    INNER JOIN AspNetUsers u ON d.UserId = u.Id
                    WHERE a.AppointmentId = @Id AND u.Email = @Email
                      AND a.Status IN ('CheckedIn', 'InProgress')", connection, tx))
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
                using (var cmd = new SqlCommand(@"
                    INSERT INTO Consultations (AppointmentId, PatientId, DoctorId, Diagnosis, CompletedAt)
                    OUTPUT INSERTED.ConsultationId
                    VALUES (@A, @P, @D, @Diag, SYSDATETIMEOFFSET())", connection, tx))
                {
                    cmd.Parameters.AddWithValue("@A", appointmentId);
                    cmd.Parameters.AddWithValue("@P", patientId);
                    cmd.Parameters.AddWithValue("@D", doctorId);
                    cmd.Parameters.AddWithValue("@Diag", Db(diagnosis?.Trim()));
                    consultationId = (int)cmd.ExecuteScalar()!;
                }

                using (var cmd = new SqlCommand(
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
                    using (var cmd = new SqlCommand(@"
                        INSERT INTO Prescriptions (ConsultationId, DoctorId)
                        OUTPUT INSERTED.PrescriptionId
                        VALUES (@C, @D)", connection, tx))
                    {
                        cmd.Parameters.AddWithValue("@C", consultationId);
                        cmd.Parameters.AddWithValue("@D", doctorId);
                        prescriptionId = (int)cmd.ExecuteScalar()!;
                    }

                    foreach (var item in valid)
                    {
                        // NappiCode is only stored when it exists in the medication list (a tampered or stale code becomes NULL)
                        using var cmd = new SqlCommand(@"
                            INSERT INTO PrescriptionItems (PrescriptionId, MedicationName, DosageInstructions, Quantity, NappiCode)
                            VALUES (@P, @M, @Dose, @Q, (SELECT TOP 1 NappiCode FROM Medications WHERE NappiCode = @N))", connection, tx);
                        cmd.Parameters.AddWithValue("@P", prescriptionId);
                        cmd.Parameters.AddWithValue("@M", item.Medication.Trim());
                        cmd.Parameters.AddWithValue("@Dose",
                            string.IsNullOrWhiteSpace(item.Dosage) ? DBNull.Value : item.Dosage.Trim());
                        cmd.Parameters.AddWithValue("@Q", Math.Max(1, item.Quantity));
                        cmd.Parameters.AddWithValue("@N",
                            string.IsNullOrWhiteSpace(item.NappiCode) ? DBNull.Value : item.NappiCode.Trim());
                        cmd.ExecuteNonQuery();
                    }
                }

                using (var cmd = new SqlCommand(@"
                    INSERT INTO AuditLogs (UserId, Action, EntityType, EntityId, Details)
                    SELECT @U, 'Patient Done', 'Appointment', @E,
                           CONCAT(pu.FirstName, ' ', pu.LastName, ' (', p.PatientNumber, ') consultation completed')
                    FROM Patients p INNER JOIN AspNetUsers pu ON p.UserId = pu.Id
                    WHERE p.PatientId = @P;

                    IF @Items > 0
                        INSERT INTO AuditLogs (UserId, Action, EntityType, EntityId, Details)
                        VALUES (@U, 'Prescription Issued', 'Appointment', @E, CONCAT(@Items, ' medication item(s)'));", connection, tx))
                {
                    cmd.Parameters.AddWithValue("@U", userId);
                    cmd.Parameters.AddWithValue("@E", appointmentId.ToString());
                    cmd.Parameters.AddWithValue("@P", patientId);
                    cmd.Parameters.AddWithValue("@Items", valid.Count);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();
                return true;
            }
            catch
            {
                try { tx.Rollback(); } catch { /* already rolled back */ }
                throw;
            }
        }

        /// <summary>True if the doctor has at least one appointment with this patient.</summary>
        public bool DoctorHasTreatedPatient(string doctorEmail, int patientId)
        {
            using var c = Open();
            using var cmd = new SqlCommand(@"
                SELECT CASE WHEN EXISTS (
                    SELECT 1 FROM Appointments a
                    INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                    INNER JOIN AspNetUsers u ON d.UserId = u.Id
                    WHERE u.Email = @E AND a.PatientId = @P) THEN 1 ELSE 0 END", c);
            cmd.Parameters.AddWithValue("@E", doctorEmail);
            cmd.Parameters.AddWithValue("@P", patientId);
            return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
        }

        /// <summary>Writes an audit row. A missing or unknown userId is stored as NULL (shown as "System").</summary>
        public void LogAudit(string? userId, string action, string entityType, string entityId, string? details = null)
        {
            using var c = Open();
            using var cmd = new SqlCommand(@"
                INSERT INTO AuditLogs (UserId, Action, EntityType, EntityId, Details, Timestamp)
                VALUES ((SELECT Id FROM AspNetUsers WHERE Id = @UserId), @Action, @EntityType, @EntityId, @Details, SYSDATETIMEOFFSET())", c);
            cmd.Parameters.AddWithValue("@UserId", Db(userId));
            cmd.Parameters.AddWithValue("@Action", Cut(action, 100));
            cmd.Parameters.AddWithValue("@EntityType", Cut(entityType, 100));
            cmd.Parameters.AddWithValue("@EntityId", Cut(entityId, 100));
            cmd.Parameters.AddWithValue("@Details", details == null ? DBNull.Value : Cut(details, 500));
            cmd.ExecuteNonQuery();
        }

        public void LogAuditByEmail(string? email, string action, string entityType, string entityId, string? details = null)
            => LogAudit(string.IsNullOrEmpty(email) ? null : GetUserIdByEmail(email), action, entityType, entityId, details);

        /// <summary>For logging that must never stop the action itself (for example signing in).</summary>
        private void TryLog(string? userId, string action, string entityType, string entityId, string? details = null)
        {
            try { LogAudit(userId, action, entityType, entityId, details); }
            catch (SqlException ex) { Console.WriteLine($"Audit log failed: {ex.Message}"); }
        }

        private static string Cut(string value, int max) => value.Length <= max ? value : value.Substring(0, max);

        public string DescribeAppointment(int appointmentId)
        {
            using var c = Open();
            using var cmd = new SqlCommand(@"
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
            return $"{patient} with {doctor} on {(DateTimeOffset)r["StartTime"]:dd MMM yyyy HH:mm}";
        }

        public List<ConsultationHistoryViewModel> GetConsultationHistory(int patientId)
        {
            var list = new List<ConsultationHistoryViewModel>();
            var byId = new Dictionary<int, ConsultationHistoryViewModel>();

            using var c = Open();
            using var cmd = new SqlCommand(@"
                SELECT c.ConsultationId, c.CompletedAt, c.Diagnosis,
                       pi.PrescriptionItemId, pi.MedicationName, pi.DosageInstructions, pi.Quantity,
                       u.FirstName, u.LastName, u.Email AS DoctorEmail
                FROM Consultations c
                INNER JOIN Doctors d ON c.DoctorId = d.DoctorId
                INNER JOIN AspNetUsers u ON d.UserId = u.Id
                LEFT JOIN Prescriptions p ON c.ConsultationId = p.ConsultationId
                LEFT JOIN PrescriptionItems pi ON p.PrescriptionId = pi.PrescriptionId
                WHERE c.PatientId = @PatientId
                ORDER BY c.CompletedAt DESC, c.ConsultationId DESC, pi.PrescriptionItemId", c);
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
                        Date = r["CompletedAt"] is DateTimeOffset dt ? dt : DateTimeOffset.MinValue,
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
        // =====================================================================
        public string? Login(string email, string password)
        {
            string? userId = null, storedHash = null, role = null;

            using var connection = Open();
            using (var cmd = new SqlCommand(@"
                SELECT u.Id, u.PasswordHash, r.Name AS Role
                FROM AspNetUsers u
                LEFT JOIN AspNetUserRoles ur ON u.Id = ur.UserId
                LEFT JOIN AspNetRoles r ON ur.RoleId = r.Id
                WHERE u.Email = @Email AND u.IsActive = 1", connection))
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
                using var up = new SqlCommand("UPDATE AspNetUsers SET PasswordHash = @H WHERE Id = @Id", connection);
                up.Parameters.AddWithValue("@H", PasswordHelper.Hash(password));
                up.Parameters.AddWithValue("@Id", userId);
                up.ExecuteNonQuery();
            }

            TryLog(userId, "Signed In", "User", email, $"Role: {role ?? "Patient"}");
            return role ?? "Patient";
        }

        public string GetUserIdByEmail(string email)
        {
            var id = ExecuteScalar("SELECT Id FROM AspNetUsers WHERE Email = @E",
                new SqlParameter("@E", email));
            return id?.ToString() ?? string.Empty;
        }

        public string GetUserDisplayName(string email)
        {
            if (string.IsNullOrEmpty(email)) return "User";

            using var c = Open();
            using var cmd = new SqlCommand("SELECT FirstName, LastName FROM AspNetUsers WHERE Email = @E", c);
            cmd.Parameters.AddWithValue("@E", email);
            using var r = cmd.ExecuteReader();
            return r.Read()
                ? NameHelper.Display(r["FirstName"] as string, r["LastName"] as string, email, "User")
                : NameHelper.Display(null, null, email, "User");
        }

        /// <summary>One round-trip with everything the doctor layout needs (name, today's counts, unread).</summary>
        public DoctorLayoutSummary GetDoctorLayoutSummary(string email)
        {
            var today = DateTime.Today;
            var (from, to) = Span(today, today.AddDays(1));

            using var c = Open();
            using var cmd = new SqlCommand(@"
                SELECT TOP 1 u.FirstName, u.LastName, u.Email,
                    (SELECT COUNT(*) FROM Appointments a INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                      WHERE d.UserId = u.Id AND a.StartTime >= @From AND a.StartTime < @To
                        AND a.Status NOT IN ('Cancelled', 'NoShow')) AS Total,
                    (SELECT COUNT(*) FROM Appointments a INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                      WHERE d.UserId = u.Id AND a.StartTime >= @From AND a.StartTime < @To
                        AND a.Status = 'Completed') AS Completed,
                    (SELECT COUNT(*) FROM Notifications n
                      WHERE n.ReadAt IS NULL AND (n.ReceiverUserId = u.Id OR n.UserId = u.Id)) AS Unread
                FROM AspNetUsers u
                WHERE u.Email = @Email", c);
            cmd.Parameters.AddWithValue("@From", from);
            cmd.Parameters.AddWithValue("@To", to);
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
            if (doctorEmail != null) sql.Append(" AND du.Email = @DocEmail");
            sql.Append(" ORDER BY a.StartTime");

            using var c = Open();
            using var cmd = new SqlCommand(sql.ToString(), c);
            if (from.HasValue) cmd.Parameters.AddWithValue("@From", new DateTimeOffset(from.Value.Date));
            if (toExclusive.HasValue) cmd.Parameters.AddWithValue("@To", new DateTimeOffset(toExclusive.Value.Date));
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
                    CheckedInAt = r["CheckedInAt"] as DateTimeOffset?,
                    PatientName = patientName,
                    PatientNumber = r["PatientNumber"] as string ?? "N/A",
                    DoctorName = NameHelper.Doctor(r["DFirst"] as string, r["DLast"] as string, r["DEmail"] as string),
                    StartTime = (DateTimeOffset)r["StartTime"],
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
            using var cmd = new SqlCommand(@"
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
                    StartTime = (DateTimeOffset)r["StartTime"],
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
            var (from, to) = Span(DateTime.Today, DateTime.Today.AddDays(1));

            using var c = Open();
            using var cmd = new SqlCommand(@"
                SELECT p.PatientId, a.AppointmentId, p.PatientNumber, p.PhoneNumber, p.DateOfBirth, p.Allergies,
                       u.FirstName, u.LastName, u.Email
                FROM Appointments a
                INNER JOIN Patients p ON a.PatientId = p.PatientId
                INNER JOIN AspNetUsers u ON p.UserId = u.Id
                INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                INNER JOIN AspNetUsers du ON d.UserId = du.Id
                WHERE du.Email = @Email
                  AND a.StartTime >= @From AND a.StartTime < @To
                  AND a.Status = 'CheckedIn'
                ORDER BY a.StartTime", c);
            cmd.Parameters.AddWithValue("@Email", doctorEmail);
            cmd.Parameters.AddWithValue("@From", from);
            cmd.Parameters.AddWithValue("@To", to);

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
            var endTime = startTime.AddMinutes(30);

            using var cmd = new SqlCommand(@"
                INSERT INTO Appointments (PatientId, DoctorId, StartTime, EndTime, Status, Reason)
                VALUES (@PId, @DId, @Start, @End, 'Confirmed', @Reason)", c);
            cmd.Parameters.AddWithValue("@PId", patientId);
            cmd.Parameters.AddWithValue("@DId", doctorId);
            cmd.Parameters.AddWithValue("@Start", new DateTimeOffset(startTime));
            cmd.Parameters.AddWithValue("@End", new DateTimeOffset(endTime));
            cmd.Parameters.AddWithValue("@Reason", string.IsNullOrWhiteSpace(reason) ? DBNull.Value : reason.Trim());
            cmd.ExecuteNonQuery();
        }

        public void UpdateAppointmentStatus(int appointmentId, string newStatus)
        {
            using var c = Open();
            using var cmd = new SqlCommand(@"
                UPDATE Appointments
                SET Status = @Status,
                    CheckedInAt = CASE WHEN @Status = 'CheckedIn' THEN SYSDATETIMEOFFSET() ELSE CheckedInAt END
                WHERE AppointmentId = @Id", c);
            cmd.Parameters.AddWithValue("@Status", newStatus);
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
            using var cmd = new SqlCommand(@"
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
            using var cmd = new SqlCommand(@"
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
            using var cmd = new SqlCommand(@"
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
            using var cmd = new SqlCommand(@"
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
                sql.Append(" AND (u.Email LIKE @Search OR u.FirstName LIKE @Search OR u.LastName LIKE @Search OR p.PatientNumber LIKE @Search OR p.PhoneNumber LIKE @Search OR CONCAT(u.FirstName, ' ', u.LastName) LIKE @Search)");
            sql.Append(" ORDER BY p.PatientId DESC");

            using var c = Open();
            using var cmd = new SqlCommand(sql.ToString(), c);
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
        // =====================================================================
        private static string EnsureRole(SqlConnection c, SqlTransaction tx, string roleName)
        {
            using var find = new SqlCommand("SELECT Id FROM AspNetRoles WHERE Name = @Name", c, tx);
            find.Parameters.AddWithValue("@Name", roleName);
            if (find.ExecuteScalar() is string existing) return existing;

            var id = Guid.NewGuid().ToString();
            using var ins = new SqlCommand(
                "INSERT INTO AspNetRoles (Id, Name, NormalizedName) VALUES (@Id, @Name, @Norm)", c, tx);
            ins.Parameters.AddWithValue("@Id", id);
            ins.Parameters.AddWithValue("@Name", roleName);
            ins.Parameters.AddWithValue("@Norm", roleName.ToUpperInvariant());
            ins.ExecuteNonQuery();
            return id;
        }

        /// <summary>Random patient number that is guaranteed unused (no UNIQUE-constraint collisions).</summary>
        private static string NewPatientNumber(SqlConnection c, SqlTransaction tx)
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                var number = $"P-{System.Security.Cryptography.RandomNumberGenerator.GetInt32(100000, 1000000)}";
                using var cmd = new SqlCommand("SELECT COUNT(*) FROM Patients WHERE PatientNumber = @N", c, tx);
                cmd.Parameters.AddWithValue("@N", number);
                if ((int)cmd.ExecuteScalar()! == 0) return number;
            }
            throw new InvalidOperationException("Could not generate a unique patient number.");
        }

        private static string InsertUser(SqlConnection c, SqlTransaction tx, string email, string password,
                                         string? firstName, string? lastName, string? phone)
        {
            var userId = Guid.NewGuid().ToString();
            using var cmd = new SqlCommand(@"
                INSERT INTO AspNetUsers (Id, Email, NormalizedEmail, UserName, NormalizedUserName, PasswordHash,
                                         SecurityStamp, IsActive, FirstName, LastName, PhoneNumber)
                VALUES (@Id, @Email, @Norm, @Email, @Norm, @Hash, @Stamp, 1, @First, @Last, @Phone)", c, tx);
            cmd.Parameters.AddWithValue("@Id", userId);
            cmd.Parameters.AddWithValue("@Email", email);
            cmd.Parameters.AddWithValue("@Norm", email.ToUpperInvariant());
            cmd.Parameters.AddWithValue("@Hash", PasswordHelper.Hash(password));
            cmd.Parameters.AddWithValue("@Stamp", Guid.NewGuid().ToString());
            cmd.Parameters.AddWithValue("@First", Db(firstName));
            cmd.Parameters.AddWithValue("@Last", Db(lastName));
            cmd.Parameters.AddWithValue("@Phone", phone ?? "");
            cmd.ExecuteNonQuery();
            return userId;
        }

        private static void LinkRole(SqlConnection c, SqlTransaction tx, string userId, string roleId)
        {
            using var cmd = new SqlCommand("INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (@U, @R)", c, tx);
            cmd.Parameters.AddWithValue("@U", userId);
            cmd.Parameters.AddWithValue("@R", roleId);
            cmd.ExecuteNonQuery();
        }

        public bool RegisterUser(string email, string password, string role, string firstName, string lastName, string phone)
        {
            using var c = Open();
            using var tx = c.BeginTransaction();
            try
            {
                using (var check = new SqlCommand("SELECT COUNT(*) FROM AspNetUsers WHERE Email = @Email", c, tx))
                {
                    check.Parameters.AddWithValue("@Email", email);
                    if ((int)check.ExecuteScalar()! > 0) { tx.Rollback(); return false; }
                }

                var userId = InsertUser(c, tx, email, password, firstName, lastName, phone);
                LinkRole(c, tx, userId, EnsureRole(c, tx, role));

                if (role == "Patient")
                {
                    using var cmd = new SqlCommand(@"
                        INSERT INTO Patients (UserId, PatientNumber, DateOfBirth, PhoneNumber, Allergies)
                        VALUES (@UserId, @PatientNumber, '1990-01-01', @Phone, 'None')", c, tx);
                    cmd.Parameters.AddWithValue("@UserId", userId);
                    cmd.Parameters.AddWithValue("@PatientNumber", NewPatientNumber(c, tx));
                    cmd.Parameters.AddWithValue("@Phone", phone ?? "");
                    cmd.ExecuteNonQuery();
                }
                else if (role == "Doctor")
                {
                    using var cmd = new SqlCommand(@"
                        INSERT INTO Doctors (UserId, Specialization, IsActive)
                        VALUES (@UserId, 'General Practice', 1)", c, tx);
                    cmd.Parameters.AddWithValue("@UserId", userId);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();
                TryLog(null, "Account Created", "User", email, $"Role: {role}");
                return true;
            }
            catch
            {
                try { tx.Rollback(); } catch { }
                throw;
            }
        }

        /// <summary>
        /// Registers a patient with a random temporary password (no more hard-coded "patient123").
        /// Returns that password so reception can hand it to the patient.
        /// </summary>
        /// 


        /// <summary>
        /// Creates a patient account using the password and personal details
        /// supplied by the patient during app registration.
        /// Returns false if the email is already registered.
        /// </summary>
        public bool RegisterPatientAccount(
            string firstName,
            string lastName,
            string email,
            string password,
            string phone,
            DateTime dob,
            string allergies,
            out string userId)
        {
            userId = string.Empty;

            using var c = Open();
            using var tx = c.BeginTransaction(IsolationLevel.Serializable);

            try
            {
                // Check for an existing account while protecting against
                // simultaneous registration attempts for the same email.
                using (var check = new SqlCommand(@"
            SELECT COUNT(*)
            FROM AspNetUsers WITH (UPDLOCK, HOLDLOCK)
            WHERE NormalizedEmail = @Email", c, tx))
                {
                    check.Parameters.AddWithValue(
                        "@Email",
                        email.Trim().ToUpperInvariant());

                    if (Convert.ToInt32(check.ExecuteScalar()) > 0)
                    {
                        tx.Rollback();
                        return false;
                    }
                }

                // Create the user and securely hash the password.
                userId = InsertUser(
                    c,
                    tx,
                    email.Trim(),
                    password,
                    firstName.Trim(),
                    lastName.Trim(),
                    phone.Trim());

                // Assign the Patient role.
                string roleId = EnsureRole(c, tx, "Patient");
                LinkRole(c, tx, userId, roleId);

                // Generate the patient number and save the actual details.
                using (var cmd = new SqlCommand(@"
            INSERT INTO Patients
                (UserId, PatientNumber, DateOfBirth, PhoneNumber, Allergies)
            VALUES
                (@UserId, @PatientNumber, @DOB, @Phone, @Allergies)", c, tx))
                {
                    cmd.Parameters.AddWithValue("@UserId", userId);
                    cmd.Parameters.AddWithValue(
                        "@PatientNumber",
                        NewPatientNumber(c, tx));
                    cmd.Parameters.AddWithValue("@DOB", dob.Date);
                    cmd.Parameters.AddWithValue(
                        "@Phone",
                        string.IsNullOrWhiteSpace(phone) ? DBNull.Value : phone.Trim());
                    cmd.Parameters.AddWithValue(
                        "@Allergies",
                        string.IsNullOrWhiteSpace(allergies)
                            ? "None"
                            : allergies.Trim());

                    cmd.ExecuteNonQuery();
                }

                tx.Commit();

                TryLog(
                    userId,
                    "Account Created",
                    "User",
                    email,
                    "Patient registered through the mobile application.");

                return true;
            }
            catch
            {
                try
                {
                    tx.Rollback();
                }
                catch
                {
                    // Transaction may already have rolled back.
                }

                userId = string.Empty;
                throw;
            }
        }

        public string RegisterPatient(string firstName, string lastName, string email, string phone, DateTime dob, string allergies)
        {
            var tempPassword = PasswordHelper.GenerateTemporaryPassword();

            using var c = Open();
            using var tx = c.BeginTransaction();
            try
            {
                using (var check = new SqlCommand(
                    "SELECT COUNT(*) FROM AspNetUsers WITH (UPDLOCK, HOLDLOCK) WHERE Email = @Email", c, tx))
                {
                    check.Parameters.AddWithValue("@Email", email);
                    if ((int)check.ExecuteScalar()! > 0)
                        throw new InvalidOperationException("A user with this email address already exists.");
                }

                var userId = InsertUser(c, tx, email, tempPassword, firstName, lastName, phone);
                LinkRole(c, tx, userId, EnsureRole(c, tx, "Patient"));

                using var cmd = new SqlCommand(@"
                    INSERT INTO Patients (UserId, PatientNumber, DateOfBirth, PhoneNumber, Allergies)
                    VALUES (@UserId, @PatientNumber, @DOB, @Phone, @Allergies)", c, tx);
                cmd.Parameters.AddWithValue("@UserId", userId);
                cmd.Parameters.AddWithValue("@PatientNumber", NewPatientNumber(c, tx));
                cmd.Parameters.AddWithValue("@DOB", dob);
                cmd.Parameters.AddWithValue("@Phone", phone ?? "");
                cmd.Parameters.AddWithValue("@Allergies", string.IsNullOrWhiteSpace(allergies) ? "None" : allergies);
                cmd.ExecuteNonQuery();

                tx.Commit();
                return tempPassword;
            }
            catch
            {
                try { tx.Rollback(); } catch { }
                throw;
            }
        }

        // =====================================================================
        //  RECEPTION
        // =====================================================================

        public bool EmailExists(string email)
            => Convert.ToInt32(ExecuteScalar("SELECT COUNT(*) FROM AspNetUsers WHERE Email = @E",
                new SqlParameter("@E", email))) > 0;

        public int CountPatientsRegisteredOn(DateTime date)
        {
            var (from, to) = Span(date, date.AddDays(1));
            return Convert.ToInt32(ExecuteScalar(
                "SELECT COUNT(*) FROM Patients WHERE CreatedAt >= @From AND CreatedAt < @To",
                new SqlParameter("@From", from), new SqlParameter("@To", to)));
        }

        /// <summary>
        /// Books a 30 minute appointment unless the doctor or the patient already has one that overlaps.
        /// Returns the new id, or null when there is a clash.
        /// </summary>
        public int? TryBookAppointment(int patientId, int doctorId, DateTime startTime, string reason)
        {
            using var c = Open();
            using var tx = c.BeginTransaction(IsolationLevel.Serializable);

            var start = new DateTimeOffset(startTime);
            var end = start.AddMinutes(30);

            if (HasClash(c, tx, patientId, doctorId, start, end, 0)) return null;

            using var cmd = new SqlCommand(@"
                INSERT INTO Appointments (PatientId, DoctorId, StartTime, EndTime, Status, Reason)
                OUTPUT INSERTED.AppointmentId
                VALUES (@P, @D, @Start, @End, 'Confirmed', @Reason)", c, tx);
            cmd.Parameters.AddWithValue("@P", patientId);
            cmd.Parameters.AddWithValue("@D", doctorId);
            cmd.Parameters.AddWithValue("@Start", start);
            cmd.Parameters.AddWithValue("@End", end);
            cmd.Parameters.AddWithValue("@Reason", string.IsNullOrWhiteSpace(reason) ? DBNull.Value : reason.Trim());
            var id = (int)cmd.ExecuteScalar()!;

            tx.Commit();
            return id;
        }

        /// <summary>Moves an open appointment to a new time. Returns false if it cannot be moved or the slot is taken.</summary>
        public bool TryRescheduleAppointment(int appointmentId, DateTime newStart)
        {
            using var c = Open();
            using var tx = c.BeginTransaction(IsolationLevel.Serializable);

            int patientId, doctorId;
            using (var find = new SqlCommand(@"
                SELECT PatientId, DoctorId FROM Appointments WITH (UPDLOCK)
                WHERE AppointmentId = @Id AND Status IN ('Requested', 'Confirmed', 'CheckedIn', 'NoShow')", c, tx))
            {
                find.Parameters.AddWithValue("@Id", appointmentId);
                using var r = find.ExecuteReader();
                if (!r.Read()) return false;
                patientId = r.GetInt32(0);
                doctorId = r.GetInt32(1);
            }

            var start = new DateTimeOffset(newStart);
            var end = start.AddMinutes(30);
            if (HasClash(c, tx, patientId, doctorId, start, end, appointmentId)) return false;

            using var cmd = new SqlCommand(@"
                UPDATE Appointments
                SET StartTime = @Start, EndTime = @End, Status = 'Confirmed', CheckedInAt = NULL
                WHERE AppointmentId = @Id", c, tx);
            cmd.Parameters.AddWithValue("@Start", start);
            cmd.Parameters.AddWithValue("@End", end);
            cmd.Parameters.AddWithValue("@Id", appointmentId);
            cmd.ExecuteNonQuery();

            tx.Commit();
            return true;
        }

        private static bool HasClash(SqlConnection c, SqlTransaction tx, int patientId, int doctorId,
                                     DateTimeOffset start, DateTimeOffset end, int ignoreAppointmentId)
        {
            using var cmd = new SqlCommand(@"
                SELECT COUNT(*) FROM Appointments WITH (UPDLOCK, HOLDLOCK)
                WHERE (DoctorId = @D OR PatientId = @P)
                  AND AppointmentId <> @Ignore
                  AND Status NOT IN ('Cancelled', 'NoShow')
                  AND StartTime < @End AND EndTime > @Start", c, tx);
            cmd.Parameters.AddWithValue("@D", doctorId);
            cmd.Parameters.AddWithValue("@P", patientId);
            cmd.Parameters.AddWithValue("@Ignore", ignoreAppointmentId);
            cmd.Parameters.AddWithValue("@Start", start);
            cmd.Parameters.AddWithValue("@End", end);
            return (int)cmd.ExecuteScalar()! > 0;
        }

        /// <summary>
        /// Status changes reception is allowed to make. Check-in only works on the day of the appointment,
        /// and a no-show only after its start time.
        /// </summary>
        public bool TryReceptionStatusChange(int appointmentId, string newStatus)
        {
            string condition;
            switch (newStatus)
            {
                case "CheckedIn":
                    condition = "Status IN ('Requested', 'Confirmed') AND StartTime >= @From AND StartTime < @To";
                    break;
                case "Confirmed":
                    condition = "Status IN ('Requested', 'CheckedIn')";
                    break;
                case "Cancelled":
                    condition = "Status IN ('Requested', 'Confirmed', 'CheckedIn')";
                    break;
                case "NoShow":
                    condition = "Status IN ('Requested', 'Confirmed') AND StartTime <= SYSDATETIMEOFFSET()";
                    break;
                default:
                    return false;
            }

            var (from, to) = Span(DateTime.Today, DateTime.Today.AddDays(1));

            using var c = Open();
            using var cmd = new SqlCommand(@"
                UPDATE Appointments
                SET Status = @Status,
                    CheckedInAt = CASE WHEN @Status = 'CheckedIn' THEN SYSDATETIMEOFFSET()
                                       WHEN @Status = 'Confirmed' THEN NULL
                                       ELSE CheckedInAt END
                WHERE AppointmentId = @Id AND " + condition, c);
            cmd.Parameters.AddWithValue("@Status", newStatus);
            cmd.Parameters.AddWithValue("@Id", appointmentId);
            cmd.Parameters.AddWithValue("@From", from);
            cmd.Parameters.AddWithValue("@To", to);
            return cmd.ExecuteNonQuery() > 0;
        }

        // =====================================================================
        //  NOTIFICATIONS
        // =====================================================================
        public List<NotificationViewModel> GetNotificationsByEmail(string email)
        {
            var list = new List<NotificationViewModel>();
            using var c = Open();
            using var cmd = new SqlCommand(@"
                SELECT n.NotificationId, n.Title, n.Message, n.Type, n.CreatedAt, n.ReadAt, su.Email AS SenderEmail
                FROM Notifications n
                LEFT JOIN AspNetUsers ru ON n.ReceiverUserId = ru.Id
                LEFT JOIN AspNetUsers uu ON n.UserId = uu.Id
                LEFT JOIN AspNetUsers su ON n.SenderUserId = su.Id
                WHERE LTRIM(RTRIM(ru.Email)) = LTRIM(RTRIM(@Email)) OR LTRIM(RTRIM(uu.Email)) = LTRIM(RTRIM(@Email))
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
                    CreatedAt = (DateTimeOffset)r["CreatedAt"],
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
            using var cmd = new SqlCommand(@"
                UPDATE Notifications SET ReadAt = SYSDATETIMEOFFSET()
                WHERE NotificationId = @Id AND ReadAt IS NULL
                  AND EXISTS (SELECT 1 FROM AspNetUsers u
                              WHERE u.Email = @Email
                                AND (u.Id = Notifications.ReceiverUserId OR u.Id = Notifications.UserId))", c);
            cmd.Parameters.AddWithValue("@Id", notificationId);
            cmd.Parameters.AddWithValue("@Email", userEmail);
            return cmd.ExecuteNonQuery() > 0;
        }

        [Obsolete("Does not check who owns the notification. Use MarkNotificationAsRead(id, userEmail).")]
        public void MarkNotificationAsRead(int notificationId)
        {
            using var c = Open();
            using var cmd = new SqlCommand("UPDATE Notifications SET ReadAt = SYSDATETIMEOFFSET() WHERE NotificationId = @Id", c);
            cmd.Parameters.AddWithValue("@Id", notificationId);
            cmd.ExecuteNonQuery();
        }

        public void MarkAllNotificationsAsReadByEmail(string email)
        {
            using var c = Open();
            using var cmd = new SqlCommand(@"
                UPDATE Notifications SET ReadAt = SYSDATETIMEOFFSET()
                WHERE ReadAt IS NULL
                  AND EXISTS (SELECT 1 FROM AspNetUsers u
                              WHERE u.Email = @Email
                                AND (u.Id = Notifications.ReceiverUserId OR u.Id = Notifications.UserId))", c);
            cmd.Parameters.AddWithValue("@Email", email);
            cmd.ExecuteNonQuery();
        }

        public List<NotificationViewModel> GetSentNotifications(string senderEmail)
        {
            var list = new List<NotificationViewModel>();
            using var c = Open();
            using var cmd = new SqlCommand(@"
                SELECT n.NotificationId, n.Title, n.Message, n.Type, n.CreatedAt, n.ReadAt,
                       ru.FirstName, ru.LastName, ru.Email AS ReceiverEmail
                FROM Notifications n
                INNER JOIN AspNetUsers su ON n.SenderUserId = su.Id
                INNER JOIN AspNetUsers ru ON n.ReceiverUserId = ru.Id
                WHERE su.Email = @SenderEmail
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
                    CreatedAt = (DateTimeOffset)r["CreatedAt"],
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
            using var cmd = new SqlCommand(@"
                INSERT INTO Notifications (UserId, SenderUserId, ReceiverUserId, Title, Message, Type, CreatedAt)
                VALUES (@UserId, @Sender, @Receiver, @Title, @Message, @Type, SYSDATETIMEOFFSET())", c);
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
            using var cmd = new SqlCommand(@"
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
            var values = new List<(string Name, object Value)>();

            void Add(string clause, string name, object value)
            {
                where.Append(clause);
                values.Add((name, value));
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
                Add(" AND (a.Action LIKE @S OR a.Details LIKE @S OR a.EntityId LIKE @S OR u.Email LIKE @S OR CONCAT(u.FirstName, ' ', u.LastName) LIKE @S)",
                    "@S", $"%{filter.Search.Trim()}%");
            if (filter.Actor == "system") where.Append(" AND a.UserId IS NULL");
            else if (!string.IsNullOrEmpty(filter.Actor)) Add(" AND a.UserId = @Actor", "@Actor", filter.Actor);
            if (!string.IsNullOrEmpty(filter.ActionName)) Add(" AND a.Action = @Action", "@Action", filter.ActionName);
            if (!string.IsNullOrEmpty(filter.EntityType)) Add(" AND a.EntityType = @Type", "@Type", filter.EntityType);
            if (filter.From.HasValue) Add(" AND a.Timestamp >= @From", "@From", new DateTimeOffset(filter.From.Value.Date));
            if (filter.To.HasValue && filter.To.Value < DateTime.MaxValue.AddDays(-1))
                Add(" AND a.Timestamp < @To", "@To", new DateTimeOffset(filter.To.Value.Date.AddDays(1)));

            const string source = " FROM AuditLogs a LEFT JOIN AspNetUsers u ON a.UserId = u.Id";

            using var c = Open();
            int total;
            using (var count = new SqlCommand("SELECT COUNT(*)" + source + where, c))
            {
                foreach (var v in values) count.Parameters.AddWithValue(v.Name, v.Value);
                total = (int)count.ExecuteScalar()!;
            }

            var sql = "SELECT a.AuditLogId, a.Action, a.EntityType, a.EntityId, a.Details, a.Timestamp, u.FirstName, u.LastName, u.Email AS UserEmail"
                      + source + where + " ORDER BY a.Timestamp DESC, a.AuditLogId DESC";
            if (pageSize > 0) sql += " OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY";

            var items = new List<AuditEntryViewModel>();
            using var cmd = new SqlCommand(sql, c);
            foreach (var v in values) cmd.Parameters.AddWithValue(v.Name, v.Value);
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
            using var cmd = new SqlCommand(sql, c);
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(new SelectListItem { Value = r["Value"].ToString(), Text = r["Text"].ToString()! });
            return list;
        }

        private static AuditLogViewModel ReadAuditRow(SqlDataReader r) => new()
        {
            AuditLogId = Convert.ToInt32(r["AuditLogId"]),
            UserName = r["UserEmail"] == DBNull.Value
                ? "System"
                : NameHelper.Display(r["FirstName"] as string, r["LastName"] as string, r["UserEmail"] as string, "System"),
            Action = r["Action"].ToString()!,
            EntityType = r["EntityType"].ToString()!,
            EntityId = r["EntityId"].ToString()!,
            Timestamp = (DateTimeOffset)r["Timestamp"]
        };

        public Dictionary<string, string> GetSettings()
        {
            var settings = new Dictionary<string, string>();
            using var c = Open();
            using var cmd = new SqlCommand("SELECT SettingKey, SettingValue FROM SystemSettings", c);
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
                    using var cmd = new SqlCommand(@"
                        IF EXISTS (SELECT 1 FROM SystemSettings WHERE SettingKey = @Key)
                            UPDATE SystemSettings SET SettingValue = @Value WHERE SettingKey = @Key
                        ELSE
                            INSERT INTO SystemSettings (SettingKey, SettingValue) VALUES (@Key, @Value)", c, tx);
                    cmd.Parameters.AddWithValue("@Key", kvp.Key);
                    cmd.Parameters.AddWithValue("@Value", kvp.Value);
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
            catch
            {
                try { tx.Rollback(); } catch { }
                throw;
            }
        }

        // =====================================================================
        //  REPORTS
        // =====================================================================
        public List<int> GetAppointmentsLast7Days(out List<string> labels)
            => GetAppointmentsByDateRange(DateTime.Today.AddDays(-6), DateTime.Today, out labels);

        /// <summary>Counts per day (inclusive range). Keyed by real date, so ranges over 7 days no longer merge.</summary>
        public List<int> GetAppointmentsByDateRange(DateTime startDate, DateTime endDate, out List<string> labels)
        {
            labels = new List<string>();
            var counts = new List<int>();
            var (from, to) = Span(startDate, endDate.AddDays(1));

            var data = new Dictionary<DateTime, int>();
            using (var c = Open())
            using (var cmd = new SqlCommand(@"
                SELECT CAST(StartTime AS DATE) AS ApptDate, COUNT(*) AS ApptCount
                FROM Appointments
                WHERE StartTime >= @Start AND StartTime < @End
                GROUP BY CAST(StartTime AS DATE)", c))
            {
                cmd.Parameters.AddWithValue("@Start", from);
                cmd.Parameters.AddWithValue("@End", to);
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
            using var cmd = new SqlCommand(sql, c);
            if (start.HasValue && end.HasValue)
            {
                var (from, to) = Span(start.Value, end.Value.AddDays(1));
                cmd.Parameters.AddWithValue("@Start", from);
                cmd.Parameters.AddWithValue("@End", to);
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
            using (var cmd = new SqlCommand(sql, c))
            {
                if (start.HasValue && end.HasValue)
                {
                    var (from, to) = Span(start.Value, end.Value.AddDays(1));
                    cmd.Parameters.AddWithValue("@Start", from);
                    cmd.Parameters.AddWithValue("@End", to);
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
            using var cmd = new SqlCommand(@"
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

            using (var cmd = new SqlCommand(@"
                SELECT
                    (SELECT COUNT(*) FROM Patients) AS TotalPatients,
                    (SELECT COUNT(*) FROM Appointments) AS TotalAppointments,
                    (SELECT COUNT(DISTINCT u.Id) FROM AspNetUsers u
                      INNER JOIN AspNetUserRoles ur ON u.Id = ur.UserId
                      INNER JOIN AspNetRoles r ON ur.RoleId = r.Id
                      WHERE u.IsActive = 1 AND r.Name <> 'Patient') AS ActiveStaff,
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

            using (var cmd = new SqlCommand(@"
                SELECT TOP 5 a.AuditLogId, a.Action, a.EntityType, a.EntityId, a.Timestamp,
                       u.FirstName, u.LastName, u.Email AS UserEmail
                FROM AuditLogs a
                LEFT JOIN AspNetUsers u ON a.UserId = u.Id
                ORDER BY a.Timestamp DESC", c))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read()) model.RecentActivity.Add(ReadAuditRow(r));
            }

            model.TopDoctors = GetDoctorWorkloads(DateTime.Today.AddDays(-30), DateTime.Today).Take(4).ToList();
            return model;
        }

        public void ToggleUserStatus(string userId, bool isActive)
        {
            using var c = Open();
            using var cmd = new SqlCommand("UPDATE AspNetUsers SET IsActive = @IsActive WHERE Id = @Id", c);
            cmd.Parameters.AddWithValue("@IsActive", isActive);
            cmd.Parameters.AddWithValue("@Id", userId);
            cmd.ExecuteNonQuery();
        }

        // =====================================================================
        //  LOW-LEVEL
        // =====================================================================
        private static void ExecuteNonQuery(SqlConnection connection, string sql)
        {
            using var command = new SqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        /// <summary>Always pass user input as SqlParameters, never concatenate it into the SQL.</summary>
        public object? ExecuteScalar(string sql, params SqlParameter[] parameters)
        {
            using var c = Open();
            using var command = new SqlCommand(sql, c);
            if (parameters.Length > 0) command.Parameters.AddRange(parameters);
            var result = command.ExecuteScalar();
            return result is DBNull ? null : result;
        }
    }
}