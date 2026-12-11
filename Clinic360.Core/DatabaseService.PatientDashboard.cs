using System;
using Microsoft.Data.SqlClient;

namespace Clinic360.Services
{
    public sealed record PatientDashboardStats(string PatientNumber, int UnreadNotifications, int UpcomingAppointments);

    /// <summary>Counts for the patient app home screen.</summary>
    public partial class DatabaseService
    {
        public PatientDashboardStats GetPatientDashboardStats(int patientId, string userId)
        {
            using var c = Open();
            using var cmd = new SqlCommand(@"
                SELECT p.PatientNumber,
                    (SELECT COUNT(*) FROM Notifications n
                      WHERE n.ReadAt IS NULL
                        AND (n.ReceiverUserId = @U OR n.UserId = @U)) AS Unread,
                    (SELECT COUNT(*) FROM Appointments a
                      WHERE a.PatientId = p.PatientId
                        AND a.Status IN ('Requested', 'Confirmed', 'CheckedIn')
                        AND a.EndTime >= SYSDATETIMEOFFSET()) AS Upcoming
                FROM Patients p
                WHERE p.PatientId = @P", c);
            cmd.Parameters.AddWithValue("@U", userId);
            cmd.Parameters.AddWithValue("@P", patientId);

            using var r = cmd.ExecuteReader();
            return r.Read()
                ? new PatientDashboardStats(
                    r["PatientNumber"] as string ?? "",
                    Convert.ToInt32(r["Unread"]),
                    Convert.ToInt32(r["Upcoming"]))
                : new PatientDashboardStats("", 0, 0);
        }
    }
}