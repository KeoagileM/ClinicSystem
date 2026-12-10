using System.ComponentModel.DataAnnotations;

namespace Clinic360.API.DTOs
{
    public class RegisterRequest
    {
        [Required, MaxLength(100)]
        public string FirstName { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string LastName { get; set; } = string.Empty;

        [Required, EmailAddress, MaxLength(256)]
        public string Email { get; set; } = string.Empty;

        // The upper limit stops someone sending a gigantic "password" to slow the server down.
        [Required, MinLength(8), MaxLength(128)]
        public string Password { get; set; } = string.Empty;

        [MaxLength(20)]
        [RegularExpression(@"^$|^[0-9+() \-]{7,20}$", ErrorMessage = "Please enter a valid phone number.")]
        public string PhoneNumber { get; set; } = string.Empty;

        [Required]
        public DateTime DateOfBirth { get; set; }

        [MaxLength(500)]
        public string Allergies { get; set; } = "None";
    }
}
