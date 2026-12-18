using System;
using Npgsql;

namespace Clinic360.Services
{
    public enum PasswordChangeResult { Done, WrongPassword, NotFound }

    /// <summary>Profile editing for the patient app. Every method is scoped to one user.</summary>
    public partial class DatabaseService
    {
        /// <summary>
        /// Updates the patient's name, phone, date of birth and allergies in one transaction.
        /// Returns false when the user has no patient record.
        /// </summary>
        public bool UpdatePatientProfile(string userId, string firstName, string lastName,
                                         string? phone, DateTime dob, string allergies)
        {
            using var c = Open();
            using var tx = c.BeginTransaction();
            try
            {
                using (var cmd = new NpgsqlCommand(@"
                    UPDATE Patients
                    SET PhoneNumber = @Phone, DateOfBirth = @DOB, Allergies = @Allergies
                    WHERE UserId = @Id", c, tx))
                {
                    cmd.Parameters.Add(Txt("@Phone", string.IsNullOrWhiteSpace(phone) ? null : phone.Trim()));
                    cmd.Parameters.Add(DateParam("@DOB", dob));
                    cmd.Parameters.AddWithValue("@Allergies", string.IsNullOrWhiteSpace(allergies) ? "None" : allergies.Trim());
                    cmd.Parameters.AddWithValue("@Id", userId);
                    if (cmd.ExecuteNonQuery() == 0) { tx.Rollback(); return false; }
                }

                using (var cmd = new NpgsqlCommand(@"
                    UPDATE AspNetUsers
                    SET FirstName = @First, LastName = @Last, PhoneNumber = @Phone
                    WHERE Id = @Id", c, tx))
                {
                    cmd.Parameters.AddWithValue("@First", firstName.Trim());
                    cmd.Parameters.AddWithValue("@Last", lastName.Trim());
                    cmd.Parameters.AddWithValue("@Phone", string.IsNullOrWhiteSpace(phone) ? "" : phone.Trim());
                    cmd.Parameters.AddWithValue("@Id", userId);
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

        /// <summary>Changes the password after verifying the current one.</summary>
        public PasswordChangeResult ChangePassword(string userId, string currentPassword, string newPassword)
        {
            using var c = Open();

            string? storedHash;
            using (var cmd = new NpgsqlCommand(
                "SELECT PasswordHash FROM AspNetUsers WHERE Id = @Id AND IsActive = TRUE", c))
            {
                cmd.Parameters.AddWithValue("@Id", userId);
                var result = cmd.ExecuteScalar();
                if (result == null) return PasswordChangeResult.NotFound;
                storedHash = result as string;
            }

            if (storedHash == null || !PasswordHelper.Verify(currentPassword, storedHash, out _))
                return PasswordChangeResult.WrongPassword;

            using var up = new NpgsqlCommand(
                "UPDATE AspNetUsers SET PasswordHash = @H, SecurityStamp = @S WHERE Id = @Id", c);
            up.Parameters.AddWithValue("@H", PasswordHelper.Hash(newPassword));
            up.Parameters.AddWithValue("@S", Guid.NewGuid().ToString());
            up.Parameters.AddWithValue("@Id", userId);
            up.ExecuteNonQuery();
            return PasswordChangeResult.Done;
        }
    }
}