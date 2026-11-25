using System;
using System.Collections.Generic;

namespace Clinic360.ViewModels
{
    public class ReportsViewModel
    {
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }

        public List<string> DailyLabels { get; set; } = new List<string>();
        public List<int> DailyData { get; set; } = new List<int>();

        public int TotalAppointments { get; set; }
        public int CompletedAppointments { get; set; }
        public int CancelledAppointments { get; set; }
        public int NoShowAppointments { get; set; }

        public List<DoctorWorkload> Workloads { get; set; } = new List<DoctorWorkload>();
    }

    public class DoctorWorkload
    {
        public string DoctorName { get; set; } = string.Empty;
        public int Count { get; set; }
        public int Percentage { get; set; }
    }
}