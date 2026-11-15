using System;
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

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
        }

        private void CreateTables()
        {
            using var connection = new SqlConnection(_connectionString);
            connection.Open();

            ExecuteNonQuery(connection, @"
                IF NOT EXISTS (SELECT * FROM sysobjects WHERE name = 'AspNetUsers' AND xtype = 'U')
                BEGIN
                    CREATE TABLE AspNetUsers (
                        Id NVARCHAR(450) PRIMARY KEY,
                        Email NVARCHAR(256), NormalizedEmail NVARCHAR(256),
                        UserName NVARCHAR(256), NormalizedUserName NVARCHAR(256),
                        PasswordHash NVARCHAR(MAX), SecurityStamp NVARCHAR(MAX), ConcurrencyStamp NVARCHAR(MAX),
                        PhoneNumber NVARCHAR(MAX), PhoneNumberConfirmed BIT NOT NULL DEFAULT 0,
                        EmailConfirmed BIT NOT NULL DEFAULT 0, TwoFactorEnabled BIT NOT NULL DEFAULT 0,
                        LockoutEnd DATETIMEOFFSET, LockoutEnabled BIT NOT NULL DEFAULT 0,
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