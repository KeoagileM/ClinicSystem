using System;
using System.Collections.Generic;

namespace Clinic360.API.Models;

public partial class Appointment
{
    public int AppointmentId { get; set; }

    public int PatientId { get; set; }

    public int DoctorId { get; set; }

    public DateTimeOffset StartTime { get; set; }

    public DateTimeOffset EndTime { get; set; }

    public string Status { get; set; } = null!;

    public string? Reason { get; set; }

    public DateTimeOffset? CheckedInAt { get; set; }

    public virtual Consultation? Consultation { get; set; }

    public virtual Doctor Doctor { get; set; } = null!;

    public virtual Patient Patient { get; set; } = null!;
}
