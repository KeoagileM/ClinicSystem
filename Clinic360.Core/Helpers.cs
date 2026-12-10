using System;
using System.Security.Cryptography;
using System.Text;

namespace Clinic360.Services
{
    /// <summary>Single place for appointment status strings (no more magic strings).</summary>
    public static class AppointmentStatus
    {
        public const string Requested = "Requested";
        public const string Confirmed = "Confirmed";
        public const string CheckedIn = "CheckedIn";
        public const string InProgress = "InProgress";
        public const string Completed = "Completed";
        public const string Cancelled = "Cancelled";
        public const string NoShow = "NoShow";

        /// <summary>Appointments that still count towards a doctor's workload.</summary>
        public static bool CountsTowardsWorkload(string status) =>
            status != Cancelled && status != NoShow;
    }

    /// <summary>One medication line on a prescription.</summary>
    public record PrescriptionLine(string Medication, string? Dosage, int Quantity, string? NappiCode = null);

    public static class NameHelper
    {
        /// <summary>"First Last" if available, otherwise a capitalised version of the email local part.</summary>
        public static string Display(string? first, string? last, string? email, string fallback)
        {
            var full = $"{first} {last}".Trim();
            if (full.Length > 0) return full;

            var local = (email ?? "").Split('@')[0];
            if (local.StartsWith("dr.", StringComparison.OrdinalIgnoreCase)) local = local[3..];
            return local.Length == 0 ? fallback : char.ToUpper(local[0]) + local[1..];
        }

        public static string Doctor(string? first, string? last, string? email)
        {
            var name = Display(first, last, email, "Unknown");
            if (name.StartsWith("Dr. ", StringComparison.OrdinalIgnoreCase)) name = name[4..];
            return "Dr. " + name;
        }

        public static string Initials(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "?";
            var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2) return $"{parts[0][0]}{parts[^1][0]}".ToUpper();
            return name.Length >= 2 ? name[..2].ToUpper() : name.ToUpper();
        }
    }

    public static class PasswordHelper
    {
        private const int Iterations = 100_000;

        /// <summary>PBKDF2 hash in the format  v2.iterations.salt.hash</summary>
        public static string Hash(string password)
        {
            var salt = RandomNumberGenerator.GetBytes(16);
            var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
            return $"v2.{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
        }

        /// <summary>
        /// Verifies new (v2) and legacy ("hash:salt" SHA-256) hashes.
        /// needsUpgrade is true when a legacy hash matched, so the caller can re-hash.
        /// </summary>
        public static bool Verify(string password, string stored, out bool needsUpgrade)
        {
            needsUpgrade = false;
            if (string.IsNullOrEmpty(stored)) return false;

            try
            {
                if (stored.StartsWith("v2.", StringComparison.Ordinal))
                {
                    var p = stored.Split('.');
                    if (p.Length != 4) return false;
                    var salt = Convert.FromBase64String(p[2]);
                    var expected = Convert.FromBase64String(p[3]);
                    var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, int.Parse(p[1]),
                        HashAlgorithmName.SHA256, expected.Length);
                    return CryptographicOperations.FixedTimeEquals(actual, expected);
                }

                var parts = stored.Split(':');
                if (parts.Length != 2) return false;
                var legacy = SHA256.HashData(Encoding.UTF8.GetBytes(password + parts[1]));
                var ok = CryptographicOperations.FixedTimeEquals(legacy, Convert.FromBase64String(parts[0]));
                needsUpgrade = ok;
                return ok;
            }
            catch (FormatException) { return false; }
        }

        public static string GenerateTemporaryPassword(int length = 12)
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
            var sb = new StringBuilder(length);
            for (int i = 0; i < length; i++)
                sb.Append(alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]);
            return sb.ToString();
        }

        // ---- Legacy API kept so any other code that still calls it keeps compiling ----
        public static string GenerateSalt() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));

        [Obsolete("Use PasswordHelper.Hash(password) instead.")]
        public static string HashPassword(string password, string salt) =>
            Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password + salt)));

        [Obsolete("Use PasswordHelper.Verify(password, stored, out needsUpgrade) instead.")]
        public static bool VerifyPassword(string password, string salt, string hash) =>
            CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(
                    Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password + salt)))),
                Encoding.UTF8.GetBytes(hash));
    }
}