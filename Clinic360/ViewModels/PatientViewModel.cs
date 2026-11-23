using System;
using System.Collections.Generic;

namespace Clinic360.ViewModels
{
    public class PatientViewModel
    {
        public int PatientId { get; set; }
        public int AppointmentId { get; set; } // <-- ADD THIS
        public string PatientNumber { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PhoneNumber { get; set; } = string.Empty;
        public string DateOfBirth { get; set; } = string.Empty;
        public string Allergies { get; set; } = "None";
        public string AvatarInitials { get; set; } = string.Empty;
        public string AvatarColorClass { get; set; } = string.Empty;
        public string Status { get; set; } = "Active";

        public List<Clinic360.ViewModels.AppointmentViewModel> Appointments { get; set; } = new List<Clinic360.ViewModels.AppointmentViewModel>();
    }
}