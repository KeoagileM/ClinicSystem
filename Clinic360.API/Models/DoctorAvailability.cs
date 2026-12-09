using System;
using System.Collections.Generic;

namespace Clinic360.API.Models;

public partial class DoctorAvailability
{
    public int AvailabilityId { get; set; }

    public int DoctorId { get; set; }

    public int DayOfWeek { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    public virtual Doctor Doctor { get; set; } = null!;
}
