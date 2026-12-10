using System.ComponentModel.DataAnnotations;

namespace Clinic360.ViewModels
{
    public class SettingsViewModel
    {
        // Clinic Profile
        [Required, StringLength(100)]
        public string ClinicName { get; set; } = "Greenway Clinic";
        [Required, StringLength(50)]
        public string PracticeNumber { get; set; } = "PR-2026-0148";
        [Required, StringLength(20)]
        public string PhoneNumber { get; set; } = "+27 11 555 0180";
        [Required, EmailAddress, StringLength(256)]
        public string EmailAddress { get; set; } = "hello@greenwayclinic.co.za";
        [Required, StringLength(500)]
        public string Address { get; set; } = "18 Greenway Road, Johannesburg, 2193";

        // Business Hours
        [Required]
        public string OpenTime { get; set; } = "08:00";
        [Required]
        public string CloseTime { get; set; } = "17:00";
        [Required(ErrorMessage = "Operating days are required."), StringLength(100)]
        public string OperatingDays { get; set; } = "Monday - Friday";

        // Security & Access
        public bool Require2FA { get; set; } = false;
        [Range(15, 1440)]
        public int SessionTimeoutMinutes { get; set; } = 120;

        // Notifications
        public bool EmailNotifications { get; set; } = true;
        public bool SmsNotifications { get; set; } = false;
    }
}