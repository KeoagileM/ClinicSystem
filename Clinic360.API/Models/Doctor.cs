using System;
using System.Collections.Generic;

namespace Clinic360.API.Models;

public partial class Doctor
{
    public int DoctorId { get; set; }

    public string UserId { get; set; } = null!;

    public string? Specialization { get; set; }

    public bool IsActive { get; set; }

    public virtual ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();

    public virtual ICollection<Consultation> Consultations { get; set; } = new List<Consultation>();

    public virtual ICollection<DoctorAvailability> DoctorAvailabilities { get; set; } = new List<DoctorAvailability>();

    public virtual ICollection<Prescription> Prescriptions { get; set; } = new List<Prescription>();

    public virtual AspNetUser User { get; set; } = null!;
}
