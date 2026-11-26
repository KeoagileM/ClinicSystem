using System;
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Clinic360.Services
{
    public class DatabaseService
    {
        private readonly string _connectionString;
        
        public DatabaseService(IConfiguration configuration)
        {
            var builder = new SqlConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection"));

            // 1. Ensure the LocalDB instance exists
            if (builder.DataSource.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase))
            {
                string instanceName = builder.DataSource.Contains('\\')
                    ? builder.DataSource.Substring(builder.DataSource.IndexOf('\\') + 1)
                    : builder.DataSource;

                try
                {
                    using var conn = new SqlConnection($"Server={builder.DataSource};Database=master;Trusted_Connection=True;TrustServerCertificate=True;");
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
                    Thread.Sleep(2000);
                }
            }

            // 2. Create the Database safely
            string masterConnectionString = $"Server={builder.DataSource};Database=master;Trusted_Connection=True;TrustServerCertificate=True;";
            string targetDatabase = builder.InitialCatalog;

            try
            {
                using (var masterConn = new SqlConnection(masterConnectionString))
                {
                    masterConn.Open();
                    using (var checkCmd = new SqlCommand($"SELECT COUNT(*) FROM sys.databases WHERE name = '{targetDatabase}'", masterConn))
                    {
                        int dbExists = (int)checkCmd.ExecuteScalar();
                        if (dbExists == 0)
                        {
                            using (var createCmd = new SqlCommand($"CREATE DATABASE [{targetDatabase}]", masterConn))
                            {
                                createCmd.ExecuteNonQuery();
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error creating database: {ex.Message}");
                throw;
            }

            // 3. Set the main connection string and create tables
            _connectionString = builder.ConnectionString;
            InitializeDatabase();
        }

        private void InitializeDatabase()
        {
            CreateTables();
        }

        private void CreateTables()
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            ExecuteNonQuery(connection, @"
                -- USERS & ROLES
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

                -- PATIENTS & DOCTORS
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
                        DayOfWeek INT NOT NULL, StartTime TIME NOT NULL, EndDate TIME NOT NULL,
                        FOREIGN KEY (DoctorId) REFERENCES Doctors(DoctorId)
                    );
                END

                -- APPOINTMENTS
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'Appointments' AND xtype = 'U')
                BEGIN
                    CREATE TABLE Appointments (
                        AppointmentId INT PRIMARY KEY IDENTITY(1,1), PatientId INT NOT NULL, DoctorId INT NOT NULL,
                        StartTime DATETIMEOFFSET NOT NULL, EndTime DATETIMEOFFSET NOT NULL,
                        Status NVARCHAR(50) NOT NULL DEFAULT 'Requested',
                        FOREIGN KEY (PatientId) REFERENCES Patients(PatientId),
                        FOREIGN KEY (DoctorId) REFERENCES Doctors(DoctorId)
                    );
                END

                -- CLINICAL DATA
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

                
                -- SYSTEM
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'AuditLogs' AND xtype = 'U')
                BEGIN
                    CREATE TABLE AuditLogs (
                        AuditLogId INT PRIMARY KEY IDENTITY(1,1), UserId NVARCHAR(450) NOT NULL,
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

                -- SYSTEM SETTINGS
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'SystemSettings' AND xtype = 'U')
                BEGIN
                    CREATE TABLE SystemSettings (
                        SettingKey NVARCHAR(100) PRIMARY KEY,
                        SettingValue NVARCHAR(500) NOT NULL
                    );
                END");

            // Migrations for existing DBs
            string migrationScript = @"
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'SenderUserId') ALTER TABLE Notifications ADD SenderUserId NVARCHAR(450) NULL;
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'ReceiverUserId') ALTER TABLE Notifications ADD ReceiverUserId NVARCHAR(450) NULL;
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'Type') ALTER TABLE Notifications ADD Type NVARCHAR(50) NOT NULL DEFAULT 'General';
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'ReadAt') ALTER TABLE Notifications ADD ReadAt DATETIMEOFFSET NULL;
                
                -- Fix for legacy UserId nullability
                IF EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'UserId' AND is_nullable = 0)
                BEGIN
                    ALTER TABLE Notifications ALTER COLUMN UserId NVARCHAR(450) NULL;
                END

                -- Add Allergies to Patients
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Patients') AND name = 'Allergies')
                BEGIN
                    ALTER TABLE Patients ADD Allergies NVARCHAR(500) NULL;
                END

                -- Adding FirstName, LastName, PhoneNumber to AspNetUsers
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('AspNetUsers') AND name = 'FirstName') 
                    ALTER TABLE AspNetUsers ADD FirstName NVARCHAR(100) NULL;
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('AspNetUsers') AND name = 'LastName') 
                    ALTER TABLE AspNetUsers ADD LastName NVARCHAR(100) NULL;
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('AspNetUsers') AND name = 'PhoneNumber') 
                    ALTER TABLE AspNetUsers ADD PhoneNumber NVARCHAR(20) NULL;
            ";
            ExecuteNonQuery(connection, migrationScript);
        }


        // --- NEW: CLINICAL & AUDIT METHODS ---
        public void SaveConsultation(int appointmentId, string diagnosis, string medication, string dosage, int quantity)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            int patientId = 0, doctorId = 0;
            using (var getCmd = new SqlCommand("SELECT PatientId, DoctorId FROM Appointments WHERE AppointmentId = @Id", connection))
            {
                getCmd.Parameters.AddWithValue("@Id", appointmentId);
                using var reader = getCmd.ExecuteReader();
                if (reader.Read())
                {
                    patientId = Convert.ToInt32(reader["PatientId"]);
                    doctorId = Convert.ToInt32(reader["DoctorId"]);
                }
            }

            if (patientId == 0 || doctorId == 0) return;

            int consultationId = 0;
            using (var cmd = new SqlCommand(@"
                INSERT INTO Consultations (AppointmentId, PatientId, DoctorId, Diagnosis, CompletedAt) 
                OUTPUT INSERTED.ConsultationId
                VALUES (@AppId, @PatId, @DocId, @Diag, SYSDATETIMEOFFSET())", connection))
            {
                cmd.Parameters.AddWithValue("@AppId", appointmentId);
                cmd.Parameters.AddWithValue("@PatId", patientId);
                cmd.Parameters.AddWithValue("@DocId", doctorId);
                cmd.Parameters.AddWithValue("@Diag", diagnosis);
                consultationId = (int)cmd.ExecuteScalar();
            }

            using (var cmd = new SqlCommand("UPDATE Appointments SET Status = 'Completed' WHERE AppointmentId = @Id", connection))
            {
                cmd.Parameters.AddWithValue("@Id", appointmentId);
                cmd.ExecuteNonQuery();
            }

            if (!string.IsNullOrWhiteSpace(medication))
            {
                int prescriptionId = 0;
                using (var cmd = new SqlCommand(@"
                    INSERT INTO Prescriptions (ConsultationId, DoctorId, PrescribedAt) 
                    OUTPUT INSERTED.PrescriptionId
                    VALUES (@ConsId, @DocId, SYSDATETIMEOFFSET())", connection))
                {
                    cmd.Parameters.AddWithValue("@ConsId", consultationId);
                    cmd.Parameters.AddWithValue("@DocId", doctorId);
                    prescriptionId = (int)cmd.ExecuteScalar();
                }

                using (var cmd = new SqlCommand(@"
                    INSERT INTO PrescriptionItems (PrescriptionId, MedicationName, DosageInstructions, Quantity)
                    VALUES (@PrescId, @MedName, @Dosage, @Qty)", connection))
                {
                    cmd.Parameters.AddWithValue("@PrescId", prescriptionId);
                    cmd.Parameters.AddWithValue("@MedName", medication);
                    cmd.Parameters.AddWithValue("@Dosage", dosage);
                    cmd.Parameters.AddWithValue("@Qty", quantity);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        public void LogAudit(string userId, string action, string entityType, string entityId)
        {
            if (string.IsNullOrEmpty(userId))
            {
                userId = ExecuteScalar("SELECT TOP 1 Id FROM AspNetUsers ORDER BY Id")?.ToString();
            }
            if (string.IsNullOrEmpty(userId)) return;

            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            using var cmd = new SqlCommand(@"
                INSERT INTO AuditLogs (UserId, Action, EntityType, EntityId, Timestamp) 
                VALUES (@UserId, @Action, @EntityType, @EntityId, SYSDATETIMEOFFSET())", connection);
            cmd.Parameters.AddWithValue("@UserId", userId);
            cmd.Parameters.AddWithValue("@Action", action);
            cmd.Parameters.AddWithValue("@EntityType", entityType);
            cmd.Parameters.AddWithValue("@EntityId", entityId);
            cmd.ExecuteNonQuery();
        }

        // --- READ METHODS ---

        public string? Login(string email, string password)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            var sql = @"
                SELECT u.Id, u.PasswordHash, r.Name AS Role
                FROM AspNetUsers u
                LEFT JOIN AspNetUserRoles ur ON u.Id = ur.UserId
                LEFT JOIN AspNetRoles r ON ur.RoleId = r.Id
                WHERE u.Email = @Email AND u.IsActive = 1";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@Email", email);

            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                var storedHash = reader["PasswordHash"].ToString()!;
                var role = reader["Role"] != DBNull.Value ? reader["Role"].ToString()! : "Patient";
                var parts = storedHash.Split(':');
                if (parts.Length == 2 && PasswordHelper.VerifyPassword(password, parts[1], parts[0]))
                {
                    return role;
                }
            }
            return null;
        }

        public string GetUserIdByEmail(string email)
        {
            var userId = ExecuteScalar($"SELECT Id FROM AspNetUsers WHERE Email = '{email}'")?.ToString();
            return userId ?? string.Empty;
        }

        public List<Clinic360.ViewModels.AppointmentViewModel> GetAppointments()
        {
            var list = new List<Clinic360.ViewModels.AppointmentViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT a.AppointmentId, a.StartTime, a.Status, d.DoctorId, 
                       ISNULL(pu.Email, 'Unknown Patient') AS PatientEmail, 
                       ISNULL(du.Email, 'Unknown Doctor') AS DoctorEmail
                FROM Appointments a
                LEFT JOIN Patients p ON a.PatientId = p.PatientId
                LEFT JOIN AspNetUsers pu ON p.UserId = pu.Id
                LEFT JOIN Doctors d ON a.DoctorId = d.DoctorId
                LEFT JOIN AspNetUsers du ON d.UserId = du.Id
                ORDER BY a.StartTime";

            using var cmd = new SqlCommand(sql, connection);
            using var reader = cmd.ExecuteReader();

            int counter = 0;
            string[] avatarColors = { "av-blue", "av-green", "av-purple", "av-amber", "av-slate" };

            while (reader.Read())
            {
                var pEmail = reader["PatientEmail"].ToString()!;
                var dEmail = reader["DoctorEmail"].ToString()!;
                var doctorId = Convert.ToInt32(reader["DoctorId"]);

                var pName = pEmail.Split('@')[0];
                pName = char.ToUpper(pName[0]) + pName.Substring(1);

                var dName = dEmail.Split('@')[0].Replace("dr.", "");
                dName = "Dr. " + char.ToUpper(dName[0]) + dName.Substring(1);
                var initials = pName.Length >= 2 ? $"{pName[0]}{pName[1]}".ToUpper() : pName.Substring(0, 1).ToUpper();

                list.Add(new Clinic360.ViewModels.AppointmentViewModel
                {
                    AppointmentId = Convert.ToInt32(reader["AppointmentId"]),
                    PatientName = pName,
                    PatientNumber = $"#P-{100000 + Convert.ToInt32(reader["AppointmentId"])}",
                    DoctorName = dName,
                    StartTime = (DateTimeOffset)reader["StartTime"],
                    Status = reader["Status"].ToString()!,
                    AvatarInitials = initials,
                    AvatarColorClass = avatarColors[counter % avatarColors.Length],
                    ColorHex = GenerateDoctorColor(doctorId)
                });
                counter++;
            }
            return list;
        }

        public List<Clinic360.ViewModels.AppointmentViewModel> GetAppointmentsByDate(DateTime date)
        {
            var list = new List<Clinic360.ViewModels.AppointmentViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT a.AppointmentId, a.StartTime, p.PatientNumber, a.Status, d.DoctorId,
                       ISNULL(pu.Email, 'Unknown Patient') AS PatientEmail, 
                       ISNULL(du.Email, 'Unknown Doctor') AS DoctorEmail
                FROM Appointments a
                LEFT JOIN Patients p ON a.PatientId = p.PatientId
                LEFT JOIN AspNetUsers pu ON p.UserId = pu.Id
                LEFT JOIN Doctors d ON a.DoctorId = d.DoctorId
                LEFT JOIN AspNetUsers du ON d.UserId = du.Id
                WHERE CAST(a.StartTime AS DATE) = CAST(@Date AS DATE)
                ORDER BY a.StartTime";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@Date", date);
            using var reader = cmd.ExecuteReader();

            int counter = 0;
            string[] avatarColors = { "av-blue", "av-green", "av-purple", "av-amber", "av-slate" };

            while (reader.Read())
            {
                var pNumber = reader["PatientNumber"].ToString()!;
                var pEmail = reader["PatientEmail"].ToString()!;
                var dEmail = reader["DoctorEmail"].ToString()!;
                var doctorId = Convert.ToInt32(reader["DoctorId"]);

                var pName = pEmail.Split('@')[0];
                pName = char.ToUpper(pName[0]) + pName.Substring(1);

                var dName = dEmail.Split('@')[0].Replace("dr.", "");
                dName = "Dr. " + char.ToUpper(dName[0]) + dName.Substring(1);
                var initials = pName.Length >= 2 ? $"{pName[0]}{pName[1]}".ToUpper() : pName.Substring(0, 1).ToUpper();

                list.Add(new Clinic360.ViewModels.AppointmentViewModel
                {
                    AppointmentId = Convert.ToInt32(reader["AppointmentId"]),
                    PatientName = pName,
                    PatientNumber = pNumber,
                    DoctorName = dName,
                    StartTime = (DateTimeOffset)reader["StartTime"],
                    Status = reader["Status"].ToString()!,
                    AvatarInitials = initials,
                    AvatarColorClass = avatarColors[counter % avatarColors.Length],
                    ColorHex = GenerateDoctorColor(doctorId)
                });
                counter++;
            }
            return list;
        }

        public List<Clinic360.ViewModels.AppointmentViewModel> GetAppointmentsForWeek(DateTime startDate, DateTime endDate)
        {
            var list = new List<Clinic360.ViewModels.AppointmentViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT a.AppointmentId, a.StartTime, a.Status, d.DoctorId,
                       ISNULL(pu.Email, 'Unknown Patient') AS PatientEmail, 
                       ISNULL(du.Email, 'Unknown Doctor') AS DoctorEmail
                FROM Appointments a
                LEFT JOIN Patients p ON a.PatientId = p.PatientId
                LEFT JOIN AspNetUsers pu ON p.UserId = pu.Id
                LEFT JOIN Doctors d ON a.DoctorId = d.DoctorId
                LEFT JOIN AspNetUsers du ON d.UserId = du.Id
                WHERE CAST(a.StartTime AS DATE) >= CAST(@Start AS DATE) 
                  AND CAST(a.StartTime AS DATE) < CAST(@End AS DATE)
                ORDER BY a.StartTime";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@Start", startDate);
            cmd.Parameters.AddWithValue("@End", endDate);
            using var reader = cmd.ExecuteReader();

            int counter = 0;
            string[] avatarColors = { "av-blue", "av-green", "av-purple", "av-amber", "av-slate" };

            while (reader.Read())
            {
                var pEmail = reader["PatientEmail"].ToString()!;
                var dEmail = reader["DoctorEmail"].ToString()!;
                var doctorId = Convert.ToInt32(reader["DoctorId"]);

                var pName = pEmail.Split('@')[0];
                pName = char.ToUpper(pName[0]) + pName.Substring(1);

                var dName = dEmail.Split('@')[0].Replace("dr.", "");
                dName = "Dr. " + char.ToUpper(dName[0]) + dName.Substring(1);
                var initials = pName.Length >= 2 ? $"{pName[0]}{pName[1]}".ToUpper() : pName.Substring(0, 1).ToUpper();

                list.Add(new Clinic360.ViewModels.AppointmentViewModel
                {
                    AppointmentId = Convert.ToInt32(reader["AppointmentId"]),
                    PatientName = pName,
                    PatientNumber = $"#P-{100000 + Convert.ToInt32(reader["AppointmentId"])}",
                    DoctorName = dName,
                    StartTime = (DateTimeOffset)reader["StartTime"],
                    Status = reader["Status"].ToString()!,
                    AvatarInitials = initials,
                    AvatarColorClass = avatarColors[counter % avatarColors.Length],
                    ColorHex = GenerateDoctorColor(doctorId)
                });
                counter++;
            }
            return list;
        }

        public List<Clinic360.ViewModels.AppointmentViewModel> GetAppointmentsByDoctorEmail(string doctorEmail, DateTime date)
        {
            var list = new List<Clinic360.ViewModels.AppointmentViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT a.AppointmentId, a.StartTime, p.PatientNumber, a.Status, d.DoctorId,
                       ISNULL(pu.Email, 'Unknown Patient') AS PatientEmail, 
                       ISNULL(du.Email, 'Unknown Doctor') AS DoctorEmail
                FROM Appointments a
                LEFT JOIN Patients p ON a.PatientId = p.PatientId
                LEFT JOIN AspNetUsers pu ON p.UserId = pu.Id
                LEFT JOIN Doctors d ON a.DoctorId = d.DoctorId
                LEFT JOIN AspNetUsers du ON d.UserId = du.Id
                WHERE du.Email = @Email AND CAST(a.StartTime AS DATE) = CAST(@Date AS DATE)
                ORDER BY a.StartTime";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@Email", doctorEmail);
            cmd.Parameters.AddWithValue("@Date", date);
            using var reader = cmd.ExecuteReader();

            int counter = 0;
            string[] avatarColors = { "av-blue", "av-green", "av-purple", "av-amber", "av-slate" };

            while (reader.Read())
            {
                var pNumber = reader["PatientNumber"].ToString()!;
                var pEmail = reader["PatientEmail"].ToString()!;
                var dEmail = reader["DoctorEmail"].ToString()!;
                var doctorId = Convert.ToInt32(reader["DoctorId"]);

                var pName = pEmail.Split('@')[0];
                pName = char.ToUpper(pName[0]) + pName.Substring(1);

                var dName = dEmail.Split('@')[0].Replace("dr.", "");
                dName = "Dr. " + char.ToUpper(dName[0]) + dName.Substring(1);
                var initials = pName.Length >= 2 ? $"{pName[0]}{pName[1]}".ToUpper() : pName.Substring(0, 1).ToUpper();

                list.Add(new Clinic360.ViewModels.AppointmentViewModel
                {
                    AppointmentId = Convert.ToInt32(reader["AppointmentId"]),
                    PatientName = pName,
                    PatientNumber = pNumber,
                    DoctorName = dName,
                    StartTime = (DateTimeOffset)reader["StartTime"],
                    Status = reader["Status"].ToString()!,
                    AvatarInitials = initials,
                    AvatarColorClass = avatarColors[counter % avatarColors.Length],
                    ColorHex = GenerateDoctorColor(doctorId)
                });
                counter++;
            }
            return list;
        }

        public List<Clinic360.ViewModels.AppointmentViewModel> GetAppointmentsForWeekByDoctorEmail(string doctorEmail, DateTime startDate, DateTime endDate)
        {
            var list = new List<Clinic360.ViewModels.AppointmentViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT a.AppointmentId, a.StartTime, a.Status, d.DoctorId,
                       ISNULL(pu.Email, 'Unknown Patient') AS PatientEmail, 
                       ISNULL(du.Email, 'Unknown Doctor') AS DoctorEmail
                FROM Appointments a
                LEFT JOIN Patients p ON a.PatientId = p.PatientId
                LEFT JOIN AspNetUsers pu ON p.UserId = pu.Id
                LEFT JOIN Doctors d ON a.DoctorId = d.DoctorId
                LEFT JOIN AspNetUsers du ON d.UserId = du.Id
                WHERE du.Email = @Email 
                  AND CAST(a.StartTime AS DATE) >= CAST(@Start AS DATE) 
                  AND CAST(a.StartTime AS DATE) < CAST(@End AS DATE)
                ORDER BY a.StartTime";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@Email", doctorEmail);
            cmd.Parameters.AddWithValue("@Start", startDate);
            cmd.Parameters.AddWithValue("@End", endDate);
            using var reader = cmd.ExecuteReader();

            int counter = 0;
            string[] avatarColors = { "av-blue", "av-green", "av-purple", "av-amber", "av-slate" };

            while (reader.Read())
            {
                var pEmail = reader["PatientEmail"].ToString()!;
                var dEmail = reader["DoctorEmail"].ToString()!;
                var doctorId = Convert.ToInt32(reader["DoctorId"]);

                var pName = pEmail.Split('@')[0];
                pName = char.ToUpper(pName[0]) + pName.Substring(1);

                var dName = dEmail.Split('@')[0].Replace("dr.", "");
                dName = "Dr. " + char.ToUpper(dName[0]) + dName.Substring(1);
                var initials = pName.Length >= 2 ? $"{pName[0]}{pName[1]}".ToUpper() : pName.Substring(0, 1).ToUpper();

                list.Add(new Clinic360.ViewModels.AppointmentViewModel
                {
                    AppointmentId = Convert.ToInt32(reader["AppointmentId"]),
                    PatientName = pName,
                    PatientNumber = $"#P-{100000 + Convert.ToInt32(reader["AppointmentId"])}",
                    DoctorName = dName,
                    StartTime = (DateTimeOffset)reader["StartTime"],
                    Status = reader["Status"].ToString()!,
                    AvatarInitials = initials,
                    AvatarColorClass = avatarColors[counter % avatarColors.Length],
                    ColorHex = GenerateDoctorColor(doctorId)
                });
                counter++;
            }
            return list;
        }

        public List<Clinic360.ViewModels.PatientViewModel> GetCheckedInPatientsByDoctorEmail(string doctorEmail)
        {
            var list = new List<Clinic360.ViewModels.PatientViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            // We filter by today's date AND ensure the status is strictly 'CheckedIn'
            string sql = @"
                SELECT p.PatientId, a.AppointmentId, p.PatientNumber, p.PhoneNumber, p.DateOfBirth, p.Allergies, u.Email
                FROM Appointments a
                INNER JOIN Patients p ON a.PatientId = p.PatientId
                INNER JOIN AspNetUsers u ON p.UserId = u.Id
                INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                INNER JOIN AspNetUsers du ON d.UserId = du.Id
                WHERE du.Email = @Email 
                  AND CAST(a.StartTime AS DATE) = CAST(GETDATE() AS DATE)
                  AND a.Status = 'CheckedIn'";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@Email", doctorEmail);
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                var email = reader["Email"].ToString()!;
                var name = email.Split('@')[0];
                var fullName = char.ToUpper(name[0]) + name.Substring(1);

                list.Add(new Clinic360.ViewModels.PatientViewModel
                {
                    PatientId = Convert.ToInt32(reader["PatientId"]),
                    AppointmentId = Convert.ToInt32(reader["AppointmentId"]),
                    PatientNumber = reader["PatientNumber"].ToString()!,
                    FullName = fullName,
                    PhoneNumber = reader["PhoneNumber"] != DBNull.Value ? reader["PhoneNumber"].ToString()! : "N/A",
                    DateOfBirth = Convert.ToDateTime(reader["DateOfBirth"]).ToString("dd MMM yyyy"),
                    Allergies = reader["Allergies"] != DBNull.Value ? reader["Allergies"].ToString()! : "None",
                    AvatarInitials = fullName.Length >= 2 ? $"{fullName[0]}{fullName[1]}".ToUpper() : fullName.Substring(0, 1).ToUpper()
                });
            }
            return list;
        }

        // --- WRITE & MISC METHODS ---

        public void CreateAppointment(int patientId, int doctorId, DateTime startTime, string reason)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            var endTime = startTime.AddMinutes(30);

            string sql = @"
                INSERT INTO Appointments (PatientId, DoctorId, StartTime, EndTime, Status) 
                VALUES (@PId, @DId, @Start, @End, 'Confirmed')";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@PId", patientId);
            cmd.Parameters.AddWithValue("@DId", doctorId);
            cmd.Parameters.AddWithValue("@Start", new DateTimeOffset(startTime));
            cmd.Parameters.AddWithValue("@End", new DateTimeOffset(endTime));
            cmd.ExecuteNonQuery();
        }

        public void UpdateAppointmentStatus(int appointmentId, string newStatus)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            string sql = "UPDATE Appointments SET Status = @Status WHERE AppointmentId = @Id";
            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@Status", newStatus);
            cmd.Parameters.AddWithValue("@Id", appointmentId);
            cmd.ExecuteNonQuery();
        }

        public List<SelectListItem> GetPatientsForDropdown()
        {
            var list = new List<SelectListItem>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            string sql = @"SELECT p.PatientId, pu.Email FROM Patients p INNER JOIN AspNetUsers pu ON p.UserId = pu.Id";
            using var cmd = new SqlCommand(sql, connection);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var email = reader["Email"].ToString()!;
                var name = email.Split('@')[0];
                list.Add(new SelectListItem { Value = reader["PatientId"].ToString(), Text = char.ToUpper(name[0]) + name.Substring(1) });
            }
            return list;
        }

        public List<SelectListItem> GetDoctorsForDropdown()
        {
            var list = new List<SelectListItem>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            string sql = @"SELECT d.DoctorId, du.Email FROM Doctors d INNER JOIN AspNetUsers du ON d.UserId = du.Id";
            using var cmd = new SqlCommand(sql, connection);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var email = reader["Email"].ToString()!;
                var name = email.Split('@')[0].Replace("dr.", "");
                list.Add(new SelectListItem { Value = reader["DoctorId"].ToString(), Text = "Dr. " + char.ToUpper(name[0]) + name.Substring(1) });
            }
            return list;
        }

        public List<Clinic360.ViewModels.DoctorFilterViewModel> GetDoctorsForFilter()
        {
            var list = new List<Clinic360.ViewModels.DoctorFilterViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            string sql = @"SELECT d.DoctorId, du.Email FROM Doctors d INNER JOIN AspNetUsers du ON d.UserId = du.Id ORDER BY d.DoctorId";
            using var cmd = new SqlCommand(sql, connection);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var doctorId = Convert.ToInt32(reader["DoctorId"]);
                var email = reader["Email"].ToString()!;
                var name = email.Split('@')[0].Replace("dr.", "");
                list.Add(new Clinic360.ViewModels.DoctorFilterViewModel
                {
                    DoctorId = doctorId,
                    DoctorName = "Dr. " + char.ToUpper(name[0]) + name.Substring(1),
                    ColorHex = GenerateDoctorColor(doctorId)
                });
            }
            return list;
        }

        public List<Clinic360.ViewModels.PatientViewModel> GetPatients(string searchString = null)
        {
            var list = new List<Clinic360.ViewModels.PatientViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"SELECT p.PatientId, p.PatientNumber, p.PhoneNumber, p.DateOfBirth, u.Email FROM Patients p INNER JOIN AspNetUsers u ON p.UserId = u.Id WHERE 1=1";

            if (!string.IsNullOrWhiteSpace(searchString))
            {
                sql += @" AND (u.Email LIKE @Search OR p.PatientNumber LIKE @Search OR p.PhoneNumber LIKE @Search)";
            }
            sql += " ORDER BY p.PatientId DESC";

            using var cmd = new SqlCommand(sql, connection);
            if (!string.IsNullOrWhiteSpace(searchString))
                cmd.Parameters.AddWithValue("@Search", $"%{searchString}%");

            using var reader = cmd.ExecuteReader();
            int counter = 0;
            string[] avatarColors = { "av-blue", "av-green", "av-purple", "av-amber", "av-slate" };

            while (reader.Read())
            {
                var email = reader["Email"].ToString()!;
                var name = email.Split('@')[0];
                var fullName = char.ToUpper(name[0]) + name.Substring(1);
                var initials = fullName.Length >= 2 ? $"{fullName[0]}{fullName[1]}".ToUpper() : fullName.Substring(0, 1).ToUpper();

                list.Add(new Clinic360.ViewModels.PatientViewModel
                {
                    PatientId = Convert.ToInt32(reader["PatientId"]),
                    PatientNumber = reader["PatientNumber"].ToString()!,
                    FullName = fullName,
                    Email = email,
                    PhoneNumber = reader["PhoneNumber"] != DBNull.Value ? reader["PhoneNumber"].ToString()! : "N/A",
                    DateOfBirth = Convert.ToDateTime(reader["DateOfBirth"]).ToString("dd MMM yyyy"),
                    AvatarInitials = initials,
                    AvatarColorClass = avatarColors[counter % avatarColors.Length]
                });
                counter++;
            }
            return list;
        }

        public List<Clinic360.ViewModels.AuditLogViewModel> GetAuditLogs()
        {
            var list = new List<Clinic360.ViewModels.AuditLogViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT a.AuditLogId, a.Action, a.EntityType, a.EntityId, a.Timestamp, 
                       ISNULL(u.Email, 'System') AS UserEmail
                FROM AuditLogs a
                LEFT JOIN AspNetUsers u ON a.UserId = u.Id
                ORDER BY a.Timestamp DESC";

            using var cmd = new SqlCommand(sql, connection);
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                var email = reader["UserEmail"].ToString()!;
                var name = email.Contains("@") ? email.Split('@')[0] : "System";
                var formattedName = name == "System" ? "System" : char.ToUpper(name[0]) + name.Substring(1);

                list.Add(new Clinic360.ViewModels.AuditLogViewModel
                {
                    AuditLogId = Convert.ToInt32(reader["AuditLogId"]),
                    UserName = formattedName,
                    Action = reader["Action"].ToString()!,
                    EntityType = reader["EntityType"].ToString()!,
                    EntityId = reader["EntityId"].ToString()!,
                    Timestamp = (DateTimeOffset)reader["Timestamp"]
                });
            }
            return list;
        }

        public bool RegisterUser(string email, string password, string role, string firstName, string lastName, string phone)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            // 1. Check if user already exists
            using var checkCmd = new SqlCommand("SELECT COUNT(*) FROM AspNetUsers WHERE Email = @Email", connection);
            checkCmd.Parameters.AddWithValue("@Email", email);
            if ((int)checkCmd.ExecuteScalar() > 0) return false;

            // 2. Hash password
            var salt = PasswordHelper.GenerateSalt();
            var hash = PasswordHelper.HashPassword(password, salt);
            var userId = Guid.NewGuid().ToString();

            // 3. Insert into AspNetUsers
            var sqlUser = @"
                INSERT INTO AspNetUsers (Id, Email, NormalizedEmail, UserName, NormalizedUserName, PasswordHash, SecurityStamp, IsActive, FirstName, LastName, PhoneNumber)
                VALUES (@Id, @Email, @NormEmail, @Email, @NormEmail, @PasswordHash, @SecurityStamp, 1, @FirstName, @LastName, @Phone)";

            using var cmdUser = new SqlCommand(sqlUser, connection);
            cmdUser.Parameters.AddWithValue("@Id", userId);
            cmdUser.Parameters.AddWithValue("@Email", email);
            cmdUser.Parameters.AddWithValue("@NormEmail", email.ToUpper());
            cmdUser.Parameters.AddWithValue("@PasswordHash", $"{hash}:{salt}");
            cmdUser.Parameters.AddWithValue("@SecurityStamp", Guid.NewGuid().ToString());
            cmdUser.Parameters.AddWithValue("@FirstName", firstName);
            cmdUser.Parameters.AddWithValue("@LastName", lastName);
            cmdUser.Parameters.AddWithValue("@Phone", phone ?? "");
            cmdUser.ExecuteNonQuery();

            // 4. Insert into Roles table (if not exists) and link User to Role
            string roleId = Guid.NewGuid().ToString();
            using var cmdRole = new SqlCommand(@"
                IF NOT EXISTS (SELECT 1 FROM AspNetRoles WHERE Name = @RoleName)
                BEGIN
                    INSERT INTO AspNetRoles (Id, Name, NormalizedName) VALUES (@Id, @RoleName, @NormRole);
                END
                ELSE
                BEGIN
                    SELECT @Id = Id FROM AspNetRoles WHERE Name = @RoleName;
                END
                INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (@UserId, @Id);", connection);
            cmdRole.Parameters.AddWithValue("@Id", roleId);
            cmdRole.Parameters.AddWithValue("@RoleName", role);
            cmdRole.Parameters.AddWithValue("@NormRole", role.ToUpper());
            cmdRole.Parameters.AddWithValue("@UserId", userId);
            cmdRole.ExecuteNonQuery();

            // 5. Insert into Patients or Doctors table based on role
            if (role == "Patient")
            {
                using var cmdPatient = new SqlCommand(@"
                    INSERT INTO Patients (UserId, PatientNumber, DateOfBirth, PhoneNumber, Allergies) 
                    VALUES (@UserId, @PatientNumber, '1990-01-01', @Phone, 'None')", connection);
                cmdPatient.Parameters.AddWithValue("@UserId", userId);
                cmdPatient.Parameters.AddWithValue("@PatientNumber", $"P-{new Random().Next(100000, 999999)}");
                cmdPatient.Parameters.AddWithValue("@Phone", phone ?? "");
                cmdPatient.ExecuteNonQuery();
            }
            else if (role == "Doctor")
            {
                using var cmdDoctor = new SqlCommand(@"
                    INSERT INTO Doctors (UserId, Specialization, IsActive) 
                    VALUES (@UserId, 'General Practice', 1)", connection);
                cmdDoctor.Parameters.AddWithValue("@UserId", userId);
                cmdDoctor.ExecuteNonQuery();
            }

            return true;
        }

        public void RegisterPatient(string firstName, string lastName, string email, string phone, DateTime dob, string allergies)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            var userId = Guid.NewGuid().ToString();
            var salt = PasswordHelper.GenerateSalt();
            var hash = PasswordHelper.HashPassword("patient123", salt);
            var dummyHash = $"{hash}:{salt}";

            var sqlUser = @"INSERT INTO AspNetUsers (Id, Email, NormalizedEmail, UserName, NormalizedUserName, PasswordHash, SecurityStamp, IsActive) VALUES (@Id, @Email, @NormEmail, @Email, @NormEmail, @Hash, @Stamp, 1)";
            using var cmdUser = new SqlCommand(sqlUser, connection);
            cmdUser.Parameters.AddWithValue("@Id", userId);
            cmdUser.Parameters.AddWithValue("@Email", email);
            cmdUser.Parameters.AddWithValue("@NormEmail", email.ToUpper());
            cmdUser.Parameters.AddWithValue("@Hash", dummyHash);
            cmdUser.Parameters.AddWithValue("@Stamp", Guid.NewGuid().ToString());
            cmdUser.ExecuteNonQuery();

            string roleId = Guid.NewGuid().ToString();
            using var cmdRole = new SqlCommand(@"IF NOT EXISTS (SELECT 1 FROM AspNetRoles WHERE Name = 'Patient') BEGIN INSERT INTO AspNetRoles (Id, Name, NormalizedName) VALUES (@Id, 'Patient', 'PATIENT'); END ELSE BEGIN SELECT @Id = Id FROM AspNetRoles WHERE Name = 'Patient'; END INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (@UserId, @Id);", connection);
            cmdRole.Parameters.AddWithValue("@Id", roleId);
            cmdRole.Parameters.AddWithValue("@UserId", userId);
            cmdRole.ExecuteNonQuery();

            using var cmdPatient = new SqlCommand(@"INSERT INTO Patients (UserId, PatientNumber, DateOfBirth, PhoneNumber, Allergies) VALUES (@UserId, @PatientNumber, @DOB, @Phone, @Allergies)", connection);
            cmdPatient.Parameters.AddWithValue("@UserId", userId);
            cmdPatient.Parameters.AddWithValue("@PatientNumber", $"P-{new Random().Next(100000, 999999)}");
            cmdPatient.Parameters.AddWithValue("@DOB", dob);
            cmdPatient.Parameters.AddWithValue("@Phone", phone ?? "");
            cmdPatient.Parameters.AddWithValue("@Allergies", allergies ?? "None");
            cmdPatient.ExecuteNonQuery();
        }

        public List<Clinic360.ViewModels.AppointmentViewModel> GetAppointmentsByPatientId(int patientId)
        {
            var list = new List<Clinic360.ViewModels.AppointmentViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            string sql = @"SELECT a.AppointmentId, a.StartTime, a.Status, d.DoctorId, ISNULL(du.Email, 'Unknown Doctor') AS DoctorEmail FROM Appointments a LEFT JOIN Doctors d ON a.DoctorId = d.DoctorId LEFT JOIN AspNetUsers du ON d.UserId = du.Id WHERE a.PatientId = @PatientId ORDER BY a.StartTime DESC";
            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@PatientId", patientId);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var dEmail = reader["DoctorEmail"].ToString()!;
                var dName = dEmail.Split('@')[0].Replace("dr.", "");
                dName = "Dr. " + char.ToUpper(dName[0]) + dName.Substring(1);
                var doctorId = Convert.ToInt32(reader["DoctorId"]);

                list.Add(new Clinic360.ViewModels.AppointmentViewModel
                {
                    AppointmentId = Convert.ToInt32(reader["AppointmentId"]),
                    StartTime = (DateTimeOffset)reader["StartTime"],
                    Status = reader["Status"].ToString()!,
                    DoctorName = dName,
                    ColorHex = GenerateDoctorColor(doctorId)
                });
            }
            return list;
        }

        // --- NOTIFICATIONS ---
        public List<Clinic360.ViewModels.NotificationViewModel> GetNotificationsByEmail(string email)
        {
            var list = new List<Clinic360.ViewModels.NotificationViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT n.NotificationId, n.Title, n.Message, n.Type, n.CreatedAt, n.ReadAt, su.Email AS SenderEmail
                FROM Notifications n
                LEFT JOIN AspNetUsers ru ON n.ReceiverUserId = ru.Id
                LEFT JOIN AspNetUsers uu ON n.UserId = uu.Id
                LEFT JOIN AspNetUsers su ON n.SenderUserId = su.Id
                WHERE LTRIM(RTRIM(ru.Email)) = LTRIM(RTRIM(@Email)) OR LTRIM(RTRIM(uu.Email)) = LTRIM(RTRIM(@Email))
                ORDER BY n.CreatedAt DESC";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@Email", email);
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                var senderEmail = reader["SenderEmail"] != DBNull.Value ? reader["SenderEmail"].ToString()! : "System";
                var senderName = senderEmail.Contains("@") ? senderEmail.Split('@')[0].Replace("dr.", "") : "System";

                list.Add(new Clinic360.ViewModels.NotificationViewModel
                {
                    NotificationId = Convert.ToInt32(reader["NotificationId"]),
                    Title = reader["Title"].ToString()!,
                    Message = reader["Message"].ToString()!,
                    Type = reader["Type"].ToString()!,
                    CreatedAt = (DateTimeOffset)reader["CreatedAt"],
                    IsRead = reader["ReadAt"] != DBNull.Value,
                    SenderName = char.ToUpper(senderName[0]) + senderName.Substring(1)
                });
            }
            return list;
        }

        public void MarkNotificationAsRead(int notificationId)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            using var cmd = new SqlCommand("UPDATE Notifications SET ReadAt = SYSDATETIMEOFFSET() WHERE NotificationId = @Id", connection);
            cmd.Parameters.AddWithValue("@Id", notificationId);
            cmd.ExecuteNonQuery();
        }

        public void MarkAllNotificationsAsReadByEmail(string email)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            string sql = @"UPDATE Notifications SET ReadAt = SYSDATETIMEOFFSET() WHERE (ReceiverUserId = (SELECT Id FROM AspNetUsers WHERE Email = @Email) OR UserId = (SELECT Id FROM AspNetUsers WHERE Email = @Email)) AND ReadAt IS NULL";
            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@Email", email);
            cmd.ExecuteNonQuery();
        }

        public List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> GetDoctorsForNotification()
        {
            var list = new List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            string sql = @"SELECT d.UserId, u.Email FROM Doctors d INNER JOIN AspNetUsers u ON d.UserId = u.Id ORDER BY u.Email";
            using var cmd = new SqlCommand(sql, connection);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var email = reader["Email"].ToString()!;
                var name = email.Split('@')[0].Replace("dr.", "");
                list.Add(new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem { Value = reader["UserId"].ToString(), Text = "Dr. " + char.ToUpper(name[0]) + name.Substring(1) });
            }
            return list;
        }

        public List<Clinic360.ViewModels.NotificationViewModel> GetSentNotifications(string senderEmail)
        {
            var list = new List<Clinic360.ViewModels.NotificationViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT n.NotificationId, n.Title, n.Message, n.Type, n.CreatedAt, n.ReadAt, ru.Email AS ReceiverEmail
                FROM Notifications n
                INNER JOIN AspNetUsers su ON n.SenderUserId = su.Id
                INNER JOIN AspNetUsers ru ON n.ReceiverUserId = ru.Id
                WHERE su.Email = @SenderEmail
                ORDER BY n.CreatedAt DESC";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@SenderEmail", senderEmail);
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                var rEmail = reader["ReceiverEmail"].ToString()!;
                var rName = rEmail.Split('@')[0].Replace("dr.", "");

                list.Add(new Clinic360.ViewModels.NotificationViewModel
                {
                    NotificationId = Convert.ToInt32(reader["NotificationId"]),
                    Title = reader["Title"].ToString()!,
                    Message = reader["Message"].ToString()!,
                    Type = reader["Type"].ToString()!,
                    CreatedAt = (DateTimeOffset)reader["CreatedAt"],
                    IsRead = reader["ReadAt"] != DBNull.Value,
                    ReceiverName = "Dr. " + char.ToUpper(rName[0]) + rName.Substring(1)
                });
            }
            return list;
        }

        public void SendNotification(string senderEmail, string receiverUserId, string title, string message, string type)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            var senderId = ExecuteScalar($"SELECT Id FROM AspNetUsers WHERE Email = '{senderEmail}'")?.ToString();
            if (string.IsNullOrEmpty(senderId)) return;

            string sql = @"INSERT INTO Notifications (UserId, SenderUserId, ReceiverUserId, Title, Message, Type, CreatedAt) VALUES (@UserId, @Sender, @Receiver, @Title, @Message, @Type, SYSDATETIMEOFFSET())";
            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@UserId", receiverUserId);
            cmd.Parameters.AddWithValue("@Sender", senderId);
            cmd.Parameters.AddWithValue("@Receiver", receiverUserId);
            cmd.Parameters.AddWithValue("@Title", title);
            cmd.Parameters.AddWithValue("@Message", message);
            cmd.Parameters.AddWithValue("@Type", type);
            cmd.ExecuteNonQuery();
        }

        public string GetUserDisplayName(string email)
        {
            if (string.IsNullOrEmpty(email)) return "User";
            var namePart = email.Split('@')[0];
            return char.ToUpper(namePart[0]) + namePart.Substring(1);
        }

        public List<Clinic360.ViewModels.ConsultationHistoryViewModel> GetConsultationHistory(int patientId)
        {
            var list = new List<Clinic360.ViewModels.ConsultationHistoryViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            // Join Consultations, Prescriptions, PrescriptionItems, and Doctors
            string sql = @"
                SELECT c.ConsultationId, c.CompletedAt, c.Diagnosis, 
                       pi.MedicationName, pi.DosageInstructions, pi.Quantity,
                       u.Email AS DoctorEmail
                FROM Consultations c
                INNER JOIN Doctors d ON c.DoctorId = d.DoctorId
                INNER JOIN AspNetUsers u ON d.UserId = u.Id
                LEFT JOIN Prescriptions p ON c.ConsultationId = p.ConsultationId
                LEFT JOIN PrescriptionItems pi ON p.PrescriptionId = pi.PrescriptionId
                WHERE c.PatientId = @PatientId
                ORDER BY c.CompletedAt DESC";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@PatientId", patientId);
            using var reader = cmd.ExecuteReader();

            int currentConsultationId = 0;
            Clinic360.ViewModels.ConsultationHistoryViewModel? currentRecord = null;

            while (reader.Read())
            {
                int cId = Convert.ToInt32(reader["ConsultationId"]);

                // If it's a new consultation, add the previous one and start a new one
                if (cId != currentConsultationId)
                {
                    if (currentRecord != null) list.Add(currentRecord);

                    var docEmail = reader["DoctorEmail"].ToString()!;
                    var docName = docEmail.Split('@')[0].Replace("dr.", "");

                    currentRecord = new Clinic360.ViewModels.ConsultationHistoryViewModel
                    {
                        ConsultationId = cId,
                        Date = (DateTimeOffset)reader["CompletedAt"],
                        Diagnosis = reader["Diagnosis"] != DBNull.Value ? reader["Diagnosis"].ToString()! : "No diagnosis recorded",
                        DoctorName = "Dr. " + char.ToUpper(docName[0]) + docName.Substring(1),
                        MedicationName = reader["MedicationName"] != DBNull.Value ? reader["MedicationName"].ToString() : null,
                        DosageInstructions = reader["DosageInstructions"] != DBNull.Value ? reader["DosageInstructions"].ToString() : null,
                        Quantity = reader["Quantity"] != DBNull.Value ? Convert.ToInt32(reader["Quantity"]) : 0
                    };
                    currentConsultationId = cId;
                }
            }

            if (currentRecord != null) list.Add(currentRecord);

            return list;
        }

        private static string GenerateDoctorColor(int doctorId)
        {
            string[] palette = { "#0ea5e9", "#10b981", "#8b5cf6", "#f59e0b", "#ef4444", "#14b8a6", "#6366f1", "#ec4899", "#84cc16", "#06b6d4", "#f97316", "#d946ef" };
            int index = (doctorId - 1) % palette.Length;
            if (index < 0) index = Math.Abs(index);
            return palette[index];
        }

        // --- SETTINGS METHODS ---

        public Dictionary<string, string> GetSettings()
        {
            var settings = new Dictionary<string, string>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            using var cmd = new SqlCommand("SELECT SettingKey, SettingValue FROM SystemSettings", connection);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                settings[reader["SettingKey"].ToString()!] = reader["SettingValue"].ToString()!;
            }
            return settings;
        }

        public void SaveSettings(Dictionary<string, string> settings)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            foreach (var kvp in settings)
            {
                // Upsert logic: Update if exists, Insert if not
                string sql = @"
            IF EXISTS (SELECT 1 FROM SystemSettings WHERE SettingKey = @Key)
                UPDATE SystemSettings SET SettingValue = @Value WHERE SettingKey = @Key
            ELSE
                INSERT INTO SystemSettings (SettingKey, SettingValue) VALUES (@Key, @Value)";

                using var cmd = new SqlCommand(sql, connection);
                cmd.Parameters.AddWithValue("@Key", kvp.Key);
                cmd.Parameters.AddWithValue("@Value", kvp.Value);
                cmd.ExecuteNonQuery();
            }
        }

        // --- REPORT METHODS ---

        public List<int> GetAppointmentsLast7Days(out List<string> labels)
        {
            var counts = new List<int>();
            labels = new List<string>();

            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            // Query for the last 7 days
            string sql = @"
                SELECT CAST(StartTime AS DATE) AS ApptDate, COUNT(*) AS ApptCount
                FROM Appointments
                WHERE StartTime >= DATEADD(day, -6, CAST(GETDATE() AS DATE))
                GROUP BY CAST(StartTime AS DATE)
                ORDER BY ApptDate";

            var dataDict = new Dictionary<string, int>();
            using (var cmd = new SqlCommand(sql, connection))
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    var date = Convert.ToDateTime(reader["ApptDate"]).ToString("ddd"); // e.g. "Mon"
                    var count = Convert.ToInt32(reader["ApptCount"]);
                    dataDict[date] = count;
                }
            }

            // Fill in missing days with 0 so the chart always shows 7 days
            for (int i = 6; i >= 0; i--)
            {
                var day = DateTime.Today.AddDays(-i);
                var dayString = day.ToString("ddd");
                labels.Add(dayString);
                counts.Add(dataDict.ContainsKey(dayString) ? dataDict[dayString] : 0);
            }

            return counts;
        }

        public (int Total, int Completed, int Cancelled, int NoShow) GetAppointmentOutcomes()
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT 
                    COUNT(*) AS Total,
                    SUM(CASE WHEN Status = 'Completed' THEN 1 ELSE 0 END) AS Completed,
                    SUM(CASE WHEN Status = 'Cancelled' THEN 1 ELSE 0 END) AS Cancelled,
                    SUM(CASE WHEN Status = 'NoShow' THEN 1 ELSE 0 END) AS NoShow
                FROM Appointments";

            using var cmd = new SqlCommand(sql, connection);
            using var reader = cmd.ExecuteReader();

            if (reader.Read())
            {
                int total = Convert.ToInt32(reader["Total"]);
                int completed = reader["Completed"] != DBNull.Value ? Convert.ToInt32(reader["Completed"]) : 0;
                int cancelled = reader["Cancelled"] != DBNull.Value ? Convert.ToInt32(reader["Cancelled"]) : 0;
                int noShow = reader["NoShow"] != DBNull.Value ? Convert.ToInt32(reader["NoShow"]) : 0;

                return (total, completed, cancelled, noShow);
            }

            return (0, 0, 0, 0);
        }

        public List<Clinic360.ViewModels.DoctorWorkload> GetDoctorWorkloads()
        {
            var list = new List<Clinic360.ViewModels.DoctorWorkload>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT u.Email, COUNT(a.AppointmentId) AS ApptCount
                FROM Appointments a
                INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                INNER JOIN AspNetUsers u ON d.UserId = u.Id
                WHERE a.Status = 'Completed'
                GROUP BY u.Email
                ORDER BY ApptCount DESC";

            using var cmd = new SqlCommand(sql, connection);
            using var reader = cmd.ExecuteReader();

            int maxCount = 1;
            var tempList = new List<(string Name, int Count)>();

            while (reader.Read())
            {
                var email = reader["Email"].ToString()!;
                var name = email.Split('@')[0].Replace("dr.", "");
                var formattedName = "Dr. " + char.ToUpper(name[0]) + name.Substring(1);
                var count = Convert.ToInt32(reader["ApptCount"]);

                if (count > maxCount) maxCount = count;
                tempList.Add((formattedName, count));
            }

            // Calculate percentages based on the highest workload
            foreach (var item in tempList)
            {
                list.Add(new Clinic360.ViewModels.DoctorWorkload
                {
                    DoctorName = item.Name,
                    Count = item.Count,
                    Percentage = (int)((double)item.Count / maxCount * 100)
                });
            }

            return list;

        }

        public List<int> GetAppointmentsByDateRange(DateTime startDate, DateTime endDate, out List<string> labels)
        {
            var counts = new List<int>();
            labels = new List<string>();

            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT CAST(StartTime AS DATE) AS ApptDate, COUNT(*) AS ApptCount
                FROM Appointments
                WHERE CAST(StartTime AS DATE) >= CAST(@Start AS DATE) 
                  AND CAST(StartTime AS DATE) <= CAST(@End AS DATE)
                GROUP BY CAST(StartTime AS DATE)
                ORDER BY ApptDate";

            var dataDict = new Dictionary<string, int>();
            using (var cmd = new SqlCommand(sql, connection))
            {
                cmd.Parameters.AddWithValue("@Start", startDate);
                cmd.Parameters.AddWithValue("@End", endDate);

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    var date = Convert.ToDateTime(reader["ApptDate"]).ToString("ddd");
                    var count = Convert.ToInt32(reader["ApptCount"]);
                    dataDict[date] = count;
                }
            }

            // Fill in missing days with 0
            for (var date = startDate; date <= endDate; date = date.AddDays(1))
            {
                var dayString = date.ToString("ddd");
                labels.Add(dayString);
                counts.Add(dataDict.ContainsKey(dayString) ? dataDict[dayString] : 0);
            }

            return counts;
        }

        public (int Total, int Completed, int Cancelled, int NoShow) GetAppointmentOutcomes(DateTime startDate, DateTime endDate)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT 
                    COUNT(*) AS Total,
                    SUM(CASE WHEN Status = 'Completed' THEN 1 ELSE 0 END) AS Completed,
                    SUM(CASE WHEN Status = 'Cancelled' THEN 1 ELSE 0 END) AS Cancelled,
                    SUM(CASE WHEN Status = 'NoShow' THEN 1 ELSE 0 END) AS NoShow
                FROM Appointments
                WHERE CAST(StartTime AS DATE) >= CAST(@Start AS DATE) 
                  AND CAST(StartTime AS DATE) <= CAST(@End AS DATE)";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@Start", startDate);
            cmd.Parameters.AddWithValue("@End", endDate);

            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                int total = Convert.ToInt32(reader["Total"]);
                int completed = reader["Completed"] != DBNull.Value ? Convert.ToInt32(reader["Completed"]) : 0;
                int cancelled = reader["Cancelled"] != DBNull.Value ? Convert.ToInt32(reader["Cancelled"]) : 0;
                int noShow = reader["NoShow"] != DBNull.Value ? Convert.ToInt32(reader["NoShow"]) : 0;

                return (total, completed, cancelled, noShow);
            }

            return (0, 0, 0, 0);
        }

        public List<Clinic360.ViewModels.DoctorWorkload> GetDoctorWorkloads(DateTime startDate, DateTime endDate)
        {
            var list = new List<Clinic360.ViewModels.DoctorWorkload>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT u.Email, COUNT(a.AppointmentId) AS ApptCount
                FROM Appointments a
                INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
                INNER JOIN AspNetUsers u ON d.UserId = u.Id
                WHERE a.Status = 'Completed'
                  AND CAST(a.StartTime AS DATE) >= CAST(@Start AS DATE) 
                  AND CAST(a.StartTime AS DATE) <= CAST(@End AS DATE)
                GROUP BY u.Email
                ORDER BY ApptCount DESC";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@Start", startDate);
            cmd.Parameters.AddWithValue("@End", endDate);

            using var reader = cmd.ExecuteReader();

            int maxCount = 1;
            var tempList = new List<(string Name, int Count)>();

            while (reader.Read())
            {
                var email = reader["Email"].ToString()!;
                var name = email.Split('@')[0].Replace("dr.", "");
                var formattedName = "Dr. " + char.ToUpper(name[0]) + name.Substring(1);
                var count = Convert.ToInt32(reader["ApptCount"]);

                if (count > maxCount) maxCount = count;
                tempList.Add((formattedName, count));
            }

            foreach (var item in tempList)
            {
                list.Add(new Clinic360.ViewModels.DoctorWorkload
                {
                    DoctorName = item.Name,
                    Count = item.Count,
                    Percentage = (int)((double)item.Count / maxCount * 100)
                });
            }

            return list;
        }

        // --- STAFF METHODS ---
        public List<Clinic360.ViewModels.StaffViewModel> GetStaff()
        {
            var list = new List<Clinic360.ViewModels.StaffViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT u.Id, u.Email, u.FirstName, u.LastName, u.PhoneNumber, u.IsActive, r.Name AS Role
                FROM AspNetUsers u
                LEFT JOIN AspNetUserRoles ur ON u.Id = ur.UserId
                LEFT JOIN AspNetRoles r ON ur.RoleId = r.Id
                ORDER BY u.FirstName, u.LastName";

            using var cmd = new SqlCommand(sql, connection);
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                var role = reader["Role"] != DBNull.Value ? reader["Role"].ToString()! : "User";
                var first = reader["FirstName"] != DBNull.Value ? reader["FirstName"].ToString() : "";
                var last = reader["LastName"] != DBNull.Value ? reader["LastName"].ToString() : "";
                var email = reader["Email"].ToString()!;

                var fullName = string.IsNullOrEmpty(first) ? email.Split('@')[0] : $"{first} {last}";
                var initials = fullName.Length >= 2 ? $"{fullName[0]}{fullName.Split(' ').Last()[0]}".ToUpper() : fullName.Substring(0, 1).ToUpper();

                list.Add(new Clinic360.ViewModels.StaffViewModel
                {
                    Id = reader["Id"].ToString()!,
                    FullName = fullName,
                    Email = email,
                    PhoneNumber = reader["PhoneNumber"] != DBNull.Value ? reader["PhoneNumber"].ToString()! : "N/A",
                    Role = role,
                    IsActive = Convert.ToBoolean(reader["IsActive"]),
                    Initials = initials
                });
            }
            return list;
        }

        // --- ADMIN DASHBOARD METHODS ---

        public Clinic360.ViewModels.AdminDashboardViewModel GetAdminDashboardData()
        {
            var model = new Clinic360.ViewModels.AdminDashboardViewModel();

            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            // 1. Get High-Level Stats
            string statsSql = @"
                SELECT 
                    (SELECT COUNT(*) FROM Patients) AS TotalPatients,
                    (SELECT COUNT(*) FROM Appointments) AS TotalAppointments,
                    (SELECT COUNT(*) FROM AspNetUsers WHERE IsActive = 1) AS ActiveStaff,
                    (SELECT COUNT(*) FROM Appointments WHERE Status = 'Completed') AS CompletedAppointments";

            using (var cmd = new SqlCommand(statsSql, connection))
            using (var reader = cmd.ExecuteReader())
            {
                if (reader.Read())
                {
                    model.TotalPatients = Convert.ToInt32(reader["TotalPatients"]);
                    model.TotalAppointments = Convert.ToInt32(reader["TotalAppointments"]);
                    model.ActiveStaff = Convert.ToInt32(reader["ActiveStaff"]);
                    model.CompletedAppointments = Convert.ToInt32(reader["CompletedAppointments"]);
                }
            }

            // 2. Get Recent Activity (Top 5 Audit Logs)
            string activitySql = @"
                SELECT TOP 5 a.AuditLogId, a.Action, a.EntityType, a.EntityId, a.Timestamp, ISNULL(u.Email, 'System') AS UserEmail
                FROM AuditLogs a
                LEFT JOIN AspNetUsers u ON a.UserId = u.Id
                ORDER BY a.Timestamp DESC";

            using (var cmd = new SqlCommand(activitySql, connection))
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    var email = reader["UserEmail"].ToString()!;
                    var name = email.Contains("@") ? email.Split('@')[0] : "System";

                    model.RecentActivity.Add(new Clinic360.ViewModels.AuditLogViewModel
                    {
                        AuditLogId = Convert.ToInt32(reader["AuditLogId"]),
                        UserName = char.ToUpper(name[0]) + name.Substring(1),
                        Action = reader["Action"].ToString()!,
                        EntityType = reader["EntityType"].ToString()!,
                        EntityId = reader["EntityId"].ToString()!,
                        Timestamp = (DateTimeOffset)reader["Timestamp"]
                    });
                }
            }

            // 3. Get Top Doctors
            model.TopDoctors = GetDoctorWorkloads(DateTime.Today.AddDays(-30), DateTime.Today).Take(4).ToList();

            return model;
        }

        public void ToggleUserStatus(string userId, bool isActive)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            string sql = "UPDATE AspNetUsers SET IsActive = @IsActive WHERE Id = @Id";
            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@IsActive", isActive);
            cmd.Parameters.AddWithValue("@Id", userId);
            cmd.ExecuteNonQuery();
        }
        private void ExecuteNonQuery(SqlConnection connection, string sql)
        {
            using var command = new SqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        public object ExecuteScalar(string sql)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            using var command = new SqlCommand(sql, connection);
            return command.ExecuteScalar();
        }
    }

    public static class PasswordHelper
    {
        public static string GenerateSalt()
        {
            using var rng = RandomNumberGenerator.Create();
            byte[] saltBytes = new byte[16];
            rng.GetBytes(saltBytes);
            return Convert.ToBase64String(saltBytes);
        }

        public static string HashPassword(string password, string salt)
        {
            using var sha256 = SHA256.Create();
            var combined = password + salt;
            byte[] bytes = Encoding.UTF8.GetBytes(combined);
            byte[] hash = sha256.ComputeHash(bytes);
            return Convert.ToBase64String(hash);
        }

        public static bool VerifyPassword(string password, string salt, string hash)
        {
            return HashPassword(password, salt) == hash;
        }
    }
}