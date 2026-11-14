using System.ComponentModel.DataAnnotations;

namespace CrimeTrackAI.Models;

public class RegisterPoliceViewModel
{
    [Required(ErrorMessage = "Full Name is required.")]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "Full Name must be between 3 and 100 characters.")]
    [Display(Name = "Full Name")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Invalid Email Address.")]
    [StringLength(100, ErrorMessage = "Email cannot exceed 100 characters.")]
    [Display(Name = "Official Email Address")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Phone Number is required.")]
    [Phone(ErrorMessage = "Invalid Phone Number.")]
    [RegularExpression(@"^[0-9]{10}$", ErrorMessage = "Phone Number must be a valid 10-digit number.")]
    [Display(Name = "Contact Phone Number")]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Badge Number is required.")]
    [StringLength(20, ErrorMessage = "Badge Number cannot exceed 20 characters.")]
    [Display(Name = "Badge Number")]
    public string BadgeNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Rank designation is required.")]
    [StringLength(50, ErrorMessage = "Rank cannot exceed 50 characters.")]
    [Display(Name = "Officer Rank")]
    public string Rank { get; set; } = string.Empty;

    [Required(ErrorMessage = "Police Station assignment is required.")]
    [StringLength(100, ErrorMessage = "Police Station cannot exceed 100 characters.")]
    [Display(Name = "Assigned Police Station")]
    public string PoliceStation { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters long.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm your password.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm Password")]
    [Compare("Password", ErrorMessage = "The password and confirmation password do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}