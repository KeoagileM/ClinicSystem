using System;
using System.Collections.Generic;
using System.Data;
using Microsoft.Data.SqlClient;

namespace Clinic360.Services
{
    public sealed record PatientAppointmentRow(
        int AppointmentId, int DoctorId, string DoctorName, string Specialization,
        DateTimeOffset StartTime, DateTimeOffset EndTime, string Status, string Reason);

    public enum PatientAppointmentResult { Done, NotFound, NotAllowed, Clash }

    /// <summary>Everything the patient app needs for appointments. Every method is scoped to one patient.</summary>
    public partial class DatabaseService
    {
        private const string PatientApptColumns = @"
            a.AppointmentId, a.DoctorId, a.StartTime, a.EndTime, a.Status, a.Reason,
            d.Specialization, du.FirstName, du.LastName, du.Email";

        private const string PatientApptFrom = @"
            FROM Appointments a
            INNER JOIN Doctors d ON a.DoctorId = d.DoctorId
            INNER JOIN AspNetUsers du ON d.UserId = du.Id";

        private static PatientAppointmentRow ReadPatientAppointment(SqlDataReader r) => new(
            Convert.ToInt32(r["AppointmentId"]),
            Convert.ToInt32(r["DoctorId"]),
            NameHelper.Doctor(r["FirstName"] as string, r["LastName"] as string, r["Email"] as string),
            r["Specialization"] as string ?? "",
            (DateTimeOffset)r["StartTime"],
            (DateTimeOffset)r["EndTime"],
            r["Status"].ToString()!,
            string.IsNullOrWhiteSpace(r["Reason"] as string) ? "General Consultation" : (string)r["Reason"]);

        public int? GetPatientIdByUserId(string userId)
        {
            var id = ExecuteScalar("SELECT PatientId FROM Patients WHERE UserId = @U",
                new SqlParameter("@U", userId));
            return id is null ? (int?)null : Convert.ToInt32(id);
        }

        public bool DoctorIsBookable(int doctorId)
        {
            var n = ExecuteScalar(@"
                SELECT COUNT(1) FROM Doctors d
                INNER JOIN AspNetUsers u ON d.UserId = u.Id
                WHERE d.DoctorId = @D AND d.IsActive = 1 AND u.IsActive = 1",
                new SqlParameter("@D", doctorId));
            return Convert.ToInt32(n) > 0;
        }

        public string? GetDoctorUserId(int doctorId)
            => ExecuteScalar("SELECT UserId FROM Doctors WHERE DoctorId = @D",
                new SqlParameter("@D", doctorId)) as string;

        public List<PatientAppointmentRow> GetPatientAppointments(int patientId)
        {
            var list = new List<PatientAppointmentRow>();
            using var c = Open();
            using var cmd = new SqlCommand(
                "SELECT " + PatientApptColumns + PatientApptFrom +
                " WHERE a.PatientId = @P ORDER BY a.StartTime DESC", c);
            cmd.Parameters.AddWithValue("@P", patientId);
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(ReadPatientAppointment(r));
            return list;
        }

        public PatientAppointmentRow? GetPatientAppointment(int patientId, int appointmentId)
        {
            using var c = Open();
            using var cmd = new SqlCommand(
                "SELECT " + PatientApptColumns + PatientApptFrom +
                " WHERE a.AppointmentId = @Id AND a.PatientId = @P", c);
            cmd.Parameters.AddWithValue("@Id", appointmentId);
            cmd.Parameters.AddWithValue("@P", patientId);
            using var r = cmd.ExecuteReader();
            return r.Read() ? ReadPatientAppointment(r) : null;
        }

        /// <summary>The soonest appointment that has not finished yet.</summary>
        public PatientAppointmentRow? GetNextPatientAppointment(int patientId)
        {
            using var c = Open();
            using var cmd = new SqlCommand(
                "SELECT TOP 1 " + PatientApptColumns + PatientApptFrom + @"
                 WHERE a.PatientId = @P
                   AND a.Status IN ('Requested', 'Confirmed', 'CheckedIn')
                   AND a.EndTime >= SYSDATETIMEOFFSET()
                 ORDER BY a.StartTime", c);
            cmd.Parameters.AddWithValue("@P", patientId);
            using var r = cmd.ExecuteReader();
            return r.Read() ? ReadPatientAppointment(r) : null;
        }

        /// <summary>Time ranges on one day that are taken for the doctor OR the patient.</summary>
        public List<(DateTimeOffset Start, DateTimeOffset End)> GetBusyIntervals(int doctorId, int patientId, DateTime day)
        {
            var list = new List<(DateTimeOffset, DateTimeOffset)>();
            using var c = Open();
            using var cmd = new SqlCommand(@"
                SELECT StartTime, EndTime FROM Appointments
                WHERE (DoctorId = @D OR PatientId = @P)
                  AND Status NOT IN ('Cancelled', 'NoShow')
                  AND StartTime < @To AND EndTime > @From", c);
            cmd.Parameters.AddWithValue("@D", doctorId);
            cmd.Parameters.AddWithValue("@P", patientId);
            cmd.Parameters.AddWithValue("@From", new DateTimeOffset(day.Date));
            cmd.Parameters.AddWithValue("@To", new DateTimeOffset(day.Date.AddDays(1)));
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(((DateTimeOffset)r["StartTime"], (DateTimeOffset)r["EndTime"]));
            return list;
        }

        /// <summary>Cancels the patient's own open appointment (Requested/Confirmed) if it is far enough away.</summary>
        public PatientAppointmentResult CancelPatientAppointment(int patientId, int appointmentId, TimeSpan minNotice)
        {
            using var c = Open();

            using (var cmd = new SqlCommand(@"
                UPDATE Appointments SET Status = 'Cancelled', CheckedInAt = NULL
                WHERE AppointmentId = @Id AND PatientId = @P
                  AND Status IN ('Requested', 'Confirmed')
                  AND StartTime >= @Earliest", c))
            {
                cmd.Parameters.AddWithValue("@Id", appointmentId);
                cmd.Parameters.AddWithValue("@P", patientId);
                cmd.Parameters.AddWithValue("@Earliest", DateTimeOffset.Now + minNotice);
                if (cmd.ExecuteNonQuery() > 0) return PatientAppointmentResult.Done;
            }

            // Nothing changed: it either is not theirs / does not exist, or it may no longer be cancelled.
            using var exists = new SqlCommand(
                "SELECT COUNT(1) FROM Appointments WHERE AppointmentId = @Id AND PatientId = @P", c);
            exists.Parameters.AddWithValue("@Id", appointmentId);
            exists.Parameters.AddWithValue("@P", patientId);
            return Convert.ToInt32(exists.ExecuteScalar()) > 0
                ? PatientAppointmentResult.NotAllowed
                : PatientAppointmentResult.NotFound;
        }

        /// <summary>Moves the patient's own open appointment to a new 30 minute slot.</summary>
        public PatientAppointmentResult ReschedulePatientAppointment(
            int patientId, int appointmentId, DateTime newStart, TimeSpan minNotice)
        {
            using var c = Open();
            using var tx = c.BeginTransaction(IsolationLevel.Serializable);

            int doctorId;
            string status;
            DateTimeOffset currentStart;

            using (var find = new SqlCommand(@"
                SELECT DoctorId, Status, StartTime FROM Appointments WITH (UPDLOCK)
                WHERE AppointmentId = @Id AND PatientId = @P", c, tx))
            {
                find.Parameters.AddWithValue("@Id", appointmentId);
                find.Parameters.AddWithValue("@P", patientId);
                using var r = find.ExecuteReader();
                if (!r.Read()) return PatientAppointmentResult.NotFound;
                doctorId = r.GetInt32(0);
                status = r.GetString(1);
                currentStart = (DateTimeOffset)r[2];
            }

            if (status is not ("Requested" or "Confirmed") || currentStart < DateTimeOffset.Now + minNotice)
                return PatientAppointmentResult.NotAllowed;

            var start = new DateTimeOffset(newStart);
            var end = start.AddMinutes(30);

            if (HasClash(c, tx, patientId, doctorId, start, end, appointmentId))
                return PatientAppointmentResult.Clash;

            using (var update = new SqlCommand(@"
                UPDATE Appointments
                SET StartTime = @Start, EndTime = @End, Status = 'Confirmed', CheckedInAt = NULL
                WHERE AppointmentId = @Id", c, tx))
            {
                update.Parameters.AddWithValue("@Start", start);
                update.Parameters.AddWithValue("@End", end);
                update.Parameters.AddWithValue("@Id", appointmentId);
                update.ExecuteNonQuery();
            }

            tx.Commit();
            return PatientAppointmentResult.Done;
        }
    }
}