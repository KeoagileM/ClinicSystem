using System;
using System.Collections.Generic;
using Microsoft.Data.SqlClient;

namespace Clinic360.Services
{
    public sealed class PatientRecordItem
    {
        public int PrescriptionItemId { get; init; }
        public DateTimeOffset PrescribedAt { get; init; }
        public string MedicationName { get; init; } = "";
        public string? DosageInstructions { get; init; }
        public int Quantity { get; init; }
        public string? NappiCode { get; init; }
        public string? Form { get; init; }
    }

    public sealed class PatientRecord
    {
        public int ConsultationId { get; init; }
        public int AppointmentId { get; init; }
        public DateTimeOffset Date { get; init; }
        public string Diagnosis { get; init; } = "";
        public string Reason { get; init; } = "";
        public int DoctorId { get; init; }
        public string DoctorName { get; init; } = "";
        public string Specialization { get; init; } = "";
        public List<PatientRecordItem> Items { get; } = new();
    }

    /// <summary>Medical records for the patient app. Every method is scoped to one patient.</summary>
    public partial class DatabaseService
    {
        /// <summary>
        /// Completed consultations with their prescribed medicines, newest first.
        /// Pass consultationId to load just one (still restricted to this patient).
        /// </summary>
        public List<PatientRecord> GetPatientRecords(int patientId, int? consultationId = null)
        {
            var list = new List<PatientRecord>();
            var byId = new Dictionary<int, PatientRecord>();

            using var c = Open();
            using var cmd = new SqlCommand(@"
                SELECT c.ConsultationId, c.AppointmentId, c.CompletedAt, c.Diagnosis,
                       a.StartTime, a.Reason,
                       d.DoctorId, d.Specialization,
                       u.FirstName, u.LastName, u.Email AS DoctorEmail,
                       pr.PrescribedAt,
                       pi.PrescriptionItemId, pi.MedicationName, pi.DosageInstructions, pi.Quantity, pi.NappiCode,
                       med.FormName
                FROM Consultations c
                INNER JOIN Appointments a ON c.AppointmentId = a.AppointmentId
                INNER JOIN Doctors d ON c.DoctorId = d.DoctorId
                INNER JOIN AspNetUsers u ON d.UserId = u.Id
                LEFT JOIN Prescriptions pr ON pr.ConsultationId = c.ConsultationId
                LEFT JOIN PrescriptionItems pi ON pi.PrescriptionId = pr.PrescriptionId
                OUTER APPLY (SELECT TOP 1 FormName FROM Medications m WHERE m.NappiCode = pi.NappiCode) med
                WHERE c.PatientId = @P
                  AND (@C IS NULL OR c.ConsultationId = @C)
                ORDER BY c.CompletedAt DESC, c.ConsultationId DESC, pi.PrescriptionItemId", c);
            cmd.Parameters.AddWithValue("@P", patientId);
            cmd.Parameters.AddWithValue("@C", consultationId.HasValue ? consultationId.Value : DBNull.Value);

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var id = Convert.ToInt32(r["ConsultationId"]);
                if (!byId.TryGetValue(id, out var record))
                {
                    var date = r["CompletedAt"] is DateTimeOffset done ? done : (DateTimeOffset)r["StartTime"];
                    record = new PatientRecord
                    {
                        ConsultationId = id,
                        AppointmentId = Convert.ToInt32(r["AppointmentId"]),
                        Date = date,
                        Diagnosis = string.IsNullOrWhiteSpace(r["Diagnosis"] as string)
                            ? "No diagnosis recorded" : (string)r["Diagnosis"],
                        Reason = string.IsNullOrWhiteSpace(r["Reason"] as string)
                            ? "General Consultation" : (string)r["Reason"],
                        DoctorId = Convert.ToInt32(r["DoctorId"]),
                        DoctorName = NameHelper.Doctor(r["FirstName"] as string, r["LastName"] as string, r["DoctorEmail"] as string),
                        Specialization = r["Specialization"] as string ?? ""
                    };
                    byId[id] = record;
                    list.Add(record);
                }

                if (r["PrescriptionItemId"] != DBNull.Value)
                {
                    record.Items.Add(new PatientRecordItem
                    {
                        PrescriptionItemId = Convert.ToInt32(r["PrescriptionItemId"]),
                        PrescribedAt = r["PrescribedAt"] is DateTimeOffset p ? p : record.Date,
                        MedicationName = r["MedicationName"].ToString()!,
                        DosageInstructions = r["DosageInstructions"] as string,
                        Quantity = Convert.ToInt32(r["Quantity"]),
                        NappiCode = r["NappiCode"] as string,
                        Form = r["FormName"] as string
                    });
                }
            }
            return list;
        }

        public string GetPatientAllergies(int patientId)
        {
            var value = ExecuteScalar("SELECT Allergies FROM Patients WHERE PatientId = @P",
                new SqlParameter("@P", patientId)) as string;
            return string.IsNullOrWhiteSpace(value) ? "None" : value;
        }
    }
}