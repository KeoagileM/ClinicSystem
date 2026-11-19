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
            SeedInitialData();
            SeedDemoData();
            SeedWelcomeNotifications();
        }

        private void CreateTables()
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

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
                        DayOfWeek INT NOT NULL, StartTime TIME NOT NULL, EndDate TIME NOT NULL,
                        FOREIGN KEY (DoctorId) REFERENCES Doctors(DoctorId)
                    );
                END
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
                END");

            string migrationScript = @"
                -- Add SenderUserId
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'SenderUserId')
                BEGIN
                    ALTER TABLE Notifications ADD SenderUserId NVARCHAR(450) NULL;
                END

                -- Add ReceiverUserId
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'ReceiverUserId')
                BEGIN
                    ALTER TABLE Notifications ADD ReceiverUserId NVARCHAR(450) NULL;
                END

                -- Add Type
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'Type')
                BEGIN
                    ALTER TABLE Notifications ADD Type NVARCHAR(50) NOT NULL DEFAULT 'General';
                END

                -- Add ReadAt
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'ReadAt')
                BEGIN
                    ALTER TABLE Notifications ADD ReadAt DATETIMEOFFSET NULL;
                END

                -- Allow UserId to be NULL (Legacy Column)
                IF EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Notifications') AND name = 'UserId' AND is_nullable = 0)
                BEGIN
                    ALTER TABLE Notifications ALTER COLUMN UserId NVARCHAR(450) NULL;
                END
            ";

            ExecuteNonQuery(connection, migrationScript);
        }

        private void SeedInitialData()
        {
            var adminExists = ExecuteScalar("SELECT COUNT(*) FROM AspNetUsers WHERE Email = 'admin@clinic360.co.za'");
            if (Convert.ToInt32(adminExists) == 0)
            {
                var salt = PasswordHelper.GenerateSalt();
                var hashedPassword = PasswordHelper.HashPassword("admin123", salt);
                var sql = @"
                    INSERT INTO AspNetUsers (Id, Email, NormalizedEmail, UserName, NormalizedUserName, PasswordHash, SecurityStamp, IsActive)
                    VALUES (@Id, @Email, @NormEmail, @Email, @NormEmail, @PasswordHash, @SecurityStamp, 1)";

                using var connection = new SqlConnection(_connectionString);
                connection.Open();
                using var command = new SqlCommand(sql, connection);
                command.Parameters.AddWithValue("@Id", Guid.NewGuid().ToString());
                command.Parameters.AddWithValue("@Email", "admin@clinic360.co.za");
                command.Parameters.AddWithValue("@NormEmail", "ADMIN@CLINIC360.CO.ZA");
                command.Parameters.AddWithValue("@PasswordHash", $"{hashedPassword}:{salt}");
                command.Parameters.AddWithValue("@SecurityStamp", Guid.NewGuid().ToString());
                command.ExecuteNonQuery();
            }

            // Seed Receptionist
            var receptionistExists = ExecuteScalar("SELECT COUNT(*) FROM AspNetUsers WHERE Email = 'receptionist@clinic360.co.za'");
            if (Convert.ToInt32(receptionistExists) == 0)
            {
                var salt = PasswordHelper.GenerateSalt();
                var hashedPassword = PasswordHelper.HashPassword("reception123", salt);
                var userId = Guid.NewGuid().ToString();

                using var connection = new SqlConnection(_connectionString);
                connection.Open();

                using var cmdUser = new SqlCommand(@"
                    INSERT INTO AspNetUsers (Id, Email, NormalizedEmail, UserName, NormalizedUserName, PasswordHash, SecurityStamp, IsActive)
                    VALUES (@Id, @Email, @NormEmail, @Email, @NormEmail, @PasswordHash, @SecurityStamp, 1)", connection);
                cmdUser.Parameters.AddWithValue("@Id", userId);
                cmdUser.Parameters.AddWithValue("@Email", "receptionist@clinic360.co.za");
                cmdUser.Parameters.AddWithValue("@NormEmail", "RECEPTIONIST@CLINIC360.CO.ZA");
                cmdUser.Parameters.AddWithValue("@PasswordHash", $"{hashedPassword}:{salt}");
                cmdUser.Parameters.AddWithValue("@SecurityStamp", Guid.NewGuid().ToString());
                cmdUser.ExecuteNonQuery();

                string roleId = Guid.NewGuid().ToString();
                using var cmdRole = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM AspNetRoles WHERE Name = 'Receptionist')
                    BEGIN
                        INSERT INTO AspNetRoles (Id, Name, NormalizedName) VALUES (@Id, 'Receptionist', 'RECEPTIONIST');
                    END
                    ELSE
                    BEGIN
                        SELECT @Id = Id FROM AspNetRoles WHERE Name = 'Receptionist';
                    END
                    INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (@UserId, @Id);", connection);
                cmdRole.Parameters.AddWithValue("@Id", roleId);
                cmdRole.Parameters.AddWithValue("@UserId", userId);
                cmdRole.ExecuteNonQuery();
            }
        }

        private void SeedDemoData()
        {
            var doctorCount = ExecuteScalar("SELECT COUNT(*) FROM Doctors");
            if (Convert.ToInt32(doctorCount) > 0) return;

            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            var salt = PasswordHelper.GenerateSalt();
            var hash = PasswordHelper.HashPassword("doctor123", salt);
            var dummyHash = $"{hash}:{salt}";

            var doctorIds = new List<int>();
            string[] docNames = { "maya", "sipho", "tessa", "noah", "keoagilemafora", "kopanoleshope" };

            foreach (var name in docNames)
            {
                var userId = Guid.NewGuid().ToString();
                using var cmdUser = new SqlCommand("INSERT INTO AspNetUsers (Id, Email, NormalizedEmail, UserName, NormalizedUserName, PasswordHash, SecurityStamp, IsActive) VALUES (@Id, @Email, @NormEmail, @Email, @NormEmail, @Hash, @Stamp, 1)", connection);
                cmdUser.Parameters.AddWithValue("@Id", userId);
                cmdUser.Parameters.AddWithValue("@Email", $"dr.{name}@clinic360.co.za");
                cmdUser.Parameters.AddWithValue("@NormEmail", $"DR.{name.ToUpper()}@CLINIC360.CO.ZA");
                cmdUser.Parameters.AddWithValue("@Hash", dummyHash);
                cmdUser.Parameters.AddWithValue("@Stamp", Guid.NewGuid().ToString());
                cmdUser.ExecuteNonQuery();

                using var cmdDoc = new SqlCommand("INSERT INTO Doctors (UserId, Specialization, IsActive) OUTPUT INSERTED.DoctorId VALUES (@UserId, 'General Practice', 1)", connection);
                cmdDoc.Parameters.AddWithValue("@UserId", userId);
                doctorIds.Add((int)cmdDoc.ExecuteScalar());
            }

            var patientIds = new List<int>();
            string[] patNames = { "ava", "marcus", "nadia", "daniel", "leo" };

            foreach (var name in patNames)
            {
                var userId = Guid.NewGuid().ToString();
                using var cmdUser = new SqlCommand("INSERT INTO AspNetUsers (Id, Email, NormalizedEmail, UserName, NormalizedUserName, PasswordHash, SecurityStamp, IsActive) VALUES (@Id, @Email, @NormEmail, @Email, @NormEmail, @Hash, @Stamp, 1)", connection);
                cmdUser.Parameters.AddWithValue("@Id", userId);
                cmdUser.Parameters.AddWithValue("@Email", $"{name}@example.com");
                cmdUser.Parameters.AddWithValue("@NormEmail", $"{name.ToUpper()}@EXAMPLE.COM");
                cmdUser.Parameters.AddWithValue("@Hash", dummyHash);
                cmdUser.Parameters.AddWithValue("@Stamp", Guid.NewGuid().ToString());
                cmdUser.ExecuteNonQuery();

                using var cmdPat = new SqlCommand("INSERT INTO Patients (UserId, PatientNumber, DateOfBirth, PhoneNumber) OUTPUT INSERTED.PatientId VALUES (@UserId, @PatNum, '1990-01-01', '0821234567')", connection);
                cmdPat.Parameters.AddWithValue("@UserId", userId);
                cmdPat.Parameters.AddWithValue("@PatNum", $"P-{new Random().Next(100000, 999999)}");
                patientIds.Add((int)cmdPat.ExecuteScalar());
            }

            var today = DateTime.Now.Date;
            var random = new Random();

            // Seed some appointments spread across today and tomorrow
            for (int i = 0; i < 10; i++)
            {
                var pId = patientIds[random.Next(patientIds.Count)];
                var dId = doctorIds[random.Next(doctorIds.Count)];
                var dayOffset = random.Next(0, 3); // 0 = today, 1 = tomorrow, 2 = day after
                var hour = random.Next(8, 17);
                var minute = random.Next(0, 2) == 0 ? 0 : 30;

                var startTime = today.AddDays(dayOffset).AddHours(hour).AddMinutes(minute);
                var endTime = startTime.AddMinutes(30);
                var status = i % 3 == 0 ? "Completed" : (i % 3 == 1 ? "Confirmed" : "CheckedIn");

                using var cmdApp = new SqlCommand("INSERT INTO Appointments (PatientId, DoctorId, StartTime, EndTime, Status) VALUES (@PId, @DId, @Start, @End, @Status)", connection);
                cmdApp.Parameters.AddWithValue("@PId", pId);
                cmdApp.Parameters.AddWithValue("@DId", dId);
                cmdApp.Parameters.AddWithValue("@Start", new DateTimeOffset(startTime));
                cmdApp.Parameters.AddWithValue("@End", new DateTimeOffset(endTime));
                cmdApp.Parameters.AddWithValue("@Status", status);
                cmdApp.ExecuteNonQuery();
            }
        }

        private void SeedWelcomeNotifications()
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            var receptionistId = ExecuteScalar("SELECT Id FROM AspNetUsers WHERE Email = 'tlhogimokgosi@gmail.com'")?.ToString();
            if (string.IsNullOrEmpty(receptionistId)) return;

            var count = ExecuteScalar($"SELECT COUNT(*) FROM Notifications WHERE ReceiverUserId = '{receptionistId}' OR UserId = '{receptionistId}'");
            if (Convert.ToInt32(count) > 0) return;

            string sql = @"
                INSERT INTO Notifications (UserId, ReceiverUserId, Title, Message, Type, CreatedAt)
                VALUES (@UserId, @UserId, 'Welcome to the Front Desk', 'Your notification system is now fully functional. You can compose messages to doctors from here.', 'General', SYSDATETIMEOFFSET())";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@UserId", receptionistId);
            cmd.ExecuteNonQuery();
        }

        public bool RegisterUser(string email, string password, string role, string firstName, string lastName, string phone)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            using var checkCmd = new SqlCommand("SELECT COUNT(*) FROM AspNetUsers WHERE Email = @Email", connection);
            checkCmd.Parameters.AddWithValue("@Email", email);
            if ((int)checkCmd.ExecuteScalar() > 0) return false;

            var salt = PasswordHelper.GenerateSalt();
            var hash = PasswordHelper.HashPassword(password, salt);
            var userId = Guid.NewGuid().ToString();

            var sqlUser = @"
                INSERT INTO AspNetUsers (Id, Email, NormalizedEmail, UserName, NormalizedUserName, PasswordHash, SecurityStamp, IsActive)
                VALUES (@Id, @Email, @NormEmail, @Email, @NormEmail, @PasswordHash, @SecurityStamp, 1)";

            using var cmdUser = new SqlCommand(sqlUser, connection);
            cmdUser.Parameters.AddWithValue("@Id", userId);
            cmdUser.Parameters.AddWithValue("@Email", email);
            cmdUser.Parameters.AddWithValue("@NormEmail", email.ToUpper());
            cmdUser.Parameters.AddWithValue("@PasswordHash", $"{hash}:{salt}");
            cmdUser.Parameters.AddWithValue("@SecurityStamp", Guid.NewGuid().ToString());
            cmdUser.ExecuteNonQuery();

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

            if (role == "Patient")
            {
                using var cmdPatient = new SqlCommand(@"
                    INSERT INTO Patients (UserId, PatientNumber, DateOfBirth, PhoneNumber) 
                    VALUES (@UserId, @PatientNumber, '1990-01-01', @Phone)", connection);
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

        public List<Clinic360.ViewModels.AppointmentViewModel> GetAppointments()
        {
            var list = new List<Clinic360.ViewModels.AppointmentViewModel>();

            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT 
                    a.AppointmentId, a.StartTime, a.Status, d.DoctorId, 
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
                SELECT 
                    a.AppointmentId, a.StartTime, a.Status, d.DoctorId,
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
                list.Add(new SelectListItem
                {
                    Value = reader["PatientId"].ToString(),
                    Text = char.ToUpper(name[0]) + name.Substring(1)
                });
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
                list.Add(new SelectListItem
                {
                    Value = reader["DoctorId"].ToString(),
                    Text = "Dr. " + char.ToUpper(name[0]) + name.Substring(1)
                });
            }
            return list;
        }

        public List<Clinic360.ViewModels.DoctorFilterViewModel> GetDoctorsForFilter()
        {
            var list = new List<Clinic360.ViewModels.DoctorFilterViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT d.DoctorId, du.Email 
                FROM Doctors d 
                INNER JOIN AspNetUsers du ON d.UserId = du.Id
                ORDER BY d.DoctorId";

            using var cmd = new SqlCommand(sql, connection);
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                var doctorId = Convert.ToInt32(reader["DoctorId"]);
                var email = reader["Email"].ToString()!;
                var name = email.Split('@')[0].Replace("dr.", "");
                var formattedName = "Dr. " + char.ToUpper(name[0]) + name.Substring(1);

                list.Add(new Clinic360.ViewModels.DoctorFilterViewModel
                {
                    DoctorId = doctorId,
                    DoctorName = formattedName,
                    ColorHex = GenerateDoctorColor(doctorId)
                });
            }
            return list;
        }

        public List<Clinic360.ViewModels.AppointmentViewModel> GetAppointmentsForWeek(DateTime startDate, DateTime endDate)
        {
            var list = new List<Clinic360.ViewModels.AppointmentViewModel>();

            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
        SELECT 
            a.AppointmentId, a.StartTime, a.Status, d.DoctorId,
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

        // --- PATIENT METHODS ---

        public List<Clinic360.ViewModels.PatientViewModel> GetPatients(string searchString = null)
        {
            var list = new List<Clinic360.ViewModels.PatientViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
        SELECT p.PatientId, p.PatientNumber, p.PhoneNumber, p.DateOfBirth, u.Email 
        FROM Patients p
        INNER JOIN AspNetUsers u ON p.UserId = u.Id
        WHERE 1=1";

            if (!string.IsNullOrWhiteSpace(searchString))
            {
                sql += @" AND (
            u.Email LIKE @Search OR 
            p.PatientNumber LIKE @Search OR 
            p.PhoneNumber LIKE @Search
        )";
            }

            sql += " ORDER BY p.PatientId DESC";

            using var cmd = new SqlCommand(sql, connection);

            if (!string.IsNullOrWhiteSpace(searchString))
            {
                cmd.Parameters.AddWithValue("@Search", $"%{searchString}%");
            }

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

        public void RegisterPatient(string firstName, string lastName, string email, string phone, DateTime dob)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            var userId = Guid.NewGuid().ToString();
            var salt = PasswordHelper.GenerateSalt();
            var hash = PasswordHelper.HashPassword("patient123", salt);
            var dummyHash = $"{hash}:{salt}";

            var sqlUser = @"
                INSERT INTO AspNetUsers (Id, Email, NormalizedEmail, UserName, NormalizedUserName, PasswordHash, SecurityStamp, IsActive)
                VALUES (@Id, @Email, @NormEmail, @Email, @NormEmail, @Hash, @Stamp, 1)";

            using var cmdUser = new SqlCommand(sqlUser, connection);
            cmdUser.Parameters.AddWithValue("@Id", userId);
            cmdUser.Parameters.AddWithValue("@Email", email);
            cmdUser.Parameters.AddWithValue("@NormEmail", email.ToUpper());
            cmdUser.Parameters.AddWithValue("@Hash", dummyHash);
            cmdUser.Parameters.AddWithValue("@Stamp", Guid.NewGuid().ToString());
            cmdUser.ExecuteNonQuery();

            string roleId = Guid.NewGuid().ToString();
            using var cmdRole = new SqlCommand(@"
                IF NOT EXISTS (SELECT 1 FROM AspNetRoles WHERE Name = 'Patient')
                BEGIN
                    INSERT INTO AspNetRoles (Id, Name, NormalizedName) VALUES (@Id, 'Patient', 'PATIENT');
                END
                ELSE
                BEGIN
                    SELECT @Id = Id FROM AspNetRoles WHERE Name = 'Patient';
                END
                INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (@UserId, @Id);", connection);
            cmdRole.Parameters.AddWithValue("@Id", roleId);
            cmdRole.Parameters.AddWithValue("@UserId", userId);
            cmdRole.ExecuteNonQuery();

            using var cmdPatient = new SqlCommand(@"
                INSERT INTO Patients (UserId, PatientNumber, DateOfBirth, PhoneNumber) 
                VALUES (@UserId, @PatientNumber, @DOB, @Phone)", connection);
            cmdPatient.Parameters.AddWithValue("@UserId", userId);
            cmdPatient.Parameters.AddWithValue("@PatientNumber", $"P-{new Random().Next(100000, 999999)}");
            cmdPatient.Parameters.AddWithValue("@DOB", dob);
            cmdPatient.Parameters.AddWithValue("@Phone", phone ?? "");
            cmdPatient.ExecuteNonQuery();
        }

        public List<Clinic360.ViewModels.AppointmentViewModel> GetAppointmentsByPatientId(int patientId)
        {
            var list = new List<Clinic360.ViewModels.AppointmentViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT a.AppointmentId, a.StartTime, a.Status, d.DoctorId,
                       ISNULL(du.Email, 'Unknown Doctor') AS DoctorEmail
                FROM Appointments a
                LEFT JOIN Doctors d ON a.DoctorId = d.DoctorId
                LEFT JOIN AspNetUsers du ON d.UserId = du.Id
                WHERE a.PatientId = @PatientId
                ORDER BY a.StartTime DESC";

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

        // --- NOTIFICATION METHODS ---

        public List<Clinic360.ViewModels.NotificationViewModel> GetNotifications(string userId)
        {
            var list = new List<Clinic360.ViewModels.NotificationViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT NotificationId, Title, Message, Type, CreatedAt, ReadAt 
                FROM Notifications 
                WHERE UserId = @UserId 
                ORDER BY CreatedAt DESC";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@UserId", userId);
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                list.Add(new Clinic360.ViewModels.NotificationViewModel
                {
                    NotificationId = Convert.ToInt32(reader["NotificationId"]),
                    Title = reader["Title"].ToString()!,
                    Message = reader["Message"].ToString()!,
                    Type = reader["Type"].ToString()!,
                    CreatedAt = (DateTimeOffset)reader["CreatedAt"],
                    IsRead = reader["ReadAt"] != DBNull.Value
                });
            }
            return list;
        }

        public void MarkNotificationAsRead(int notificationId)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            string sql = "UPDATE Notifications SET ReadAt = SYSDATETIMEOFFSET() WHERE NotificationId = @Id";
            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@Id", notificationId);
            cmd.ExecuteNonQuery();
        }

        public void MarkAllNotificationsAsRead(string userId)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();
            string sql = "UPDATE Notifications SET ReadAt = SYSDATETIMEOFFSET() WHERE UserId = @UserId AND ReadAt IS NULL";
            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@UserId", userId);
            cmd.ExecuteNonQuery();
        }

        public List<Clinic360.ViewModels.NotificationViewModel> GetNotificationsByEmail(string email)
        {
            var list = new List<Clinic360.ViewModels.NotificationViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            // We use LTRIM(RTRIM()) to ignore accidental spaces in the database emails
            // We also match EITHER ReceiverUserId or the legacy UserId
            string sql = @"
                SELECT n.NotificationId, n.Title, n.Message, n.Type, n.CreatedAt, n.ReadAt,
                       su.Email AS SenderEmail
                FROM Notifications n
                LEFT JOIN AspNetUsers ru ON n.ReceiverUserId = ru.Id
                LEFT JOIN AspNetUsers uu ON n.UserId = uu.Id
                LEFT JOIN AspNetUsers su ON n.SenderUserId = su.Id
                WHERE LTRIM(RTRIM(ru.Email)) = LTRIM(RTRIM(@Email)) 
                   OR LTRIM(RTRIM(uu.Email)) = LTRIM(RTRIM(@Email))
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


        public void MarkAllNotificationsAsReadByEmail(string email)
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                UPDATE Notifications 
                SET ReadAt = SYSDATETIMEOFFSET() 
                WHERE ReceiverUserId = (SELECT Id FROM AspNetUsers WHERE Email = @Email) 
                AND ReadAt IS NULL";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@Email", email);
            cmd.ExecuteNonQuery();
        }

        private static string GenerateDoctorColor(int doctorId)
        {
            string[] palette = {
                "#0ea5e9", "#10b981", "#8b5cf6", "#f59e0b", "#ef4444",
                "#14b8a6", "#6366f1", "#ec4899", "#84cc16", "#06b6d4",
                "#f97316", "#d946ef"
            };
            int index = (doctorId - 1) % palette.Length;
            if (index < 0) index = Math.Abs(index);
            return palette[index];
        }

        public List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> GetDoctorsForNotification()
        {
            var list = new List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT d.UserId, u.Email 
                FROM Doctors d 
                INNER JOIN AspNetUsers u ON d.UserId = u.Id
                ORDER BY u.Email";

            using var cmd = new SqlCommand(sql, connection);
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                var email = reader["Email"].ToString()!;
                var name = email.Split('@')[0].Replace("dr.", "");

                var formattedName = "Dr. " + char.ToUpper(name[0]) + name.Substring(1);

                list.Add(new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
                {
                    Value = reader["UserId"].ToString(),
                    Text = formattedName
                });
            }
            return list;
        }

        public List<Clinic360.ViewModels.NotificationViewModel> GetSentNotifications(string senderEmail)
        {
            var list = new List<Clinic360.ViewModels.NotificationViewModel>();
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            string sql = @"
                SELECT n.NotificationId, n.Title, n.Message, n.Type, n.CreatedAt, n.ReadAt,
                       su.Email AS SenderEmail, ru.Email AS ReceiverEmail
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

            string sql = @"
                INSERT INTO Notifications (UserId, SenderUserId, ReceiverUserId, Title, Message, Type, CreatedAt)
                VALUES (@UserId, @Sender, @Receiver, @Title, @Message, @Type, SYSDATETIMEOFFSET())";

            using var cmd = new SqlCommand(sql, connection);
            cmd.Parameters.AddWithValue("@UserId", receiverUserId);
            cmd.Parameters.AddWithValue("@Sender", senderId);
            cmd.Parameters.AddWithValue("@Receiver", receiverUserId);
            cmd.Parameters.AddWithValue("@Title", title);
            cmd.Parameters.AddWithValue("@Message", message);
            cmd.Parameters.AddWithValue("@Type", type);
            cmd.ExecuteNonQuery();
        }

        public List<Clinic360.ViewModels.AppointmentViewModel> GetAppointmentsByDoctorEmail(string doctorEmail, DateTime date)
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
        public string GetUserDisplayName(string email)
        {
            // If the email is "receptionist@clinic360.co.za", return "Receptionist"
            if (string.IsNullOrEmpty(email)) return "User";

            var namePart = email.Split('@')[0];

            // Capitalize the first letter
            return char.ToUpper(namePart[0]) + namePart.Substring(1);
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