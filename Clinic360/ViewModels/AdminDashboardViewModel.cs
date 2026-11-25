using System.Collections.Generic;

namespace Clinic360.ViewModels
{
    public class AdminDashboardViewModel
    {
        // High-level stats
        public int TotalPatients { get; set; }
        public int TotalAppointments { get; set; }
        public int ActiveStaff { get; set; }
        public int CompletedAppointments { get; set; }

        // Recent Activity (Audit Logs)
        public List<AuditLogViewModel> RecentActivity { get; set; } = new List<AuditLogViewModel>();

        // Staff workload (Top 5 doctors)
        public List<DoctorWorkload> TopDoctors { get; set; } = new List<DoctorWorkload>();
    }
}