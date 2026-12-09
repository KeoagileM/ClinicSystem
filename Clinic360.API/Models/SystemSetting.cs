using System;
using System.Collections.Generic;

namespace Clinic360.API.Models;

public partial class SystemSetting
{
    public string SettingKey { get; set; } = null!;

    public string SettingValue { get; set; } = null!;
}
