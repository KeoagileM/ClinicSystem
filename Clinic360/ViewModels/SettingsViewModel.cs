namespace Clinic360.ViewModels
{
    public class SettingsViewModel
    {
        // Clinic Profile
        public string ClinicName { get; set; } = "Greenway Clinic";
        public string PracticeNumber { get; set; } = "PR-2026-0148";
        public string PhoneNumber { get; set; } = "+27 11 555 0180";
        public string EmailAddress { get; set; } = "hello@greenwayclinic.co.za";
        public string Address { get; set; } = "18 Greenway Road, Johannesburg, 2193";

        // Business Hours
        public string OpenTime { get; set; } = "08:00";
        public string CloseTime { get; set; } = "17:00";
        public string OperatingDays { get; set; } = "Monday - Friday";

        // Security & Access
        public bool Require2FA { get; set; } = false;
        public int SessionTimeoutMinutes { get; set; } = 120;

        // Notifications
        public bool EmailNotifications { get; set; } = true;
        public bool SmsNotifications { get; set; } = false;
    }
}