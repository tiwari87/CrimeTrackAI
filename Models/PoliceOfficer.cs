
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CrimeTrackAI.Models;

public class PoliceOfficer
{
    [Key]
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    [ForeignKey(nameof(UserId))]
    public Microsoft.AspNetCore.Identity.IdentityUser? User { get; set; }

    [Required(ErrorMessage = "Full Name is required.")]
    [StringLength(100)]
    [Display(Name = "Full Name")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Badge Number is required.")]
    [StringLength(20)]
    [Display(Name = "Badge Number")]
    public string BadgeNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Rank is required.")]
    [StringLength(50)]
    public string Rank { get; set; } = string.Empty;

    [Required(ErrorMessage = "Police Station is required.")]
    [StringLength(100)]
    [Display(Name = "Police Station")]
    public string PoliceStation { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress]
    [StringLength(100)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Phone Number is required.")]
    [Phone]
    [StringLength(15)]
    [Display(Name = "Phone Number")]
    public string PhoneNumber { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
