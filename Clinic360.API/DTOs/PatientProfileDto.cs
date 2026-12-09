namespace Clinic360.API.DTOs
{
    public class PatientProfileDto
    {
        public int PatientId { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string PatientNumber { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PhoneNumber { get; set; } = string.Empty;
        public DateTime DateOfBirth { get; set; }
        public string Allergies { get; set; } = string.Empty;
    }
}