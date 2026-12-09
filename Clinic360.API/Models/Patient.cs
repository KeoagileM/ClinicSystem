using System;
using System.Collections.Generic;

namespace Clinic360.API.Models;

public partial class Patient
{
    public int PatientId { get; set; }

    public string UserId { get; set; } = null!;

    public string PatientNumber { get; set; } = null!;

    public DateOnly DateOfBirth { get; set; }

    public string? PhoneNumber { get; set; }

    public string? Allergies { get; set; }

    public DateTimeOffset? CreatedAt { get; set; }

    public virtual ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();

    public virtual ICollection<Consultation> Consultations { get; set; } = new List<Consultation>();

    public virtual AspNetUser User { get; set; } = null!;
}
