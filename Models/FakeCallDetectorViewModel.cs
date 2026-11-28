using System.ComponentModel.DataAnnotations;

namespace CrimeTrackAI.Models;

/// <summary>
/// ViewModel for the Citizen Fake / Suspicious Call Analyzer and Reporting form.
/// </summary>
public class FakeCallDetectorViewModel
{
    [StringLength(20, ErrorMessage = "Caller phone number cannot exceed 20 characters.")]
    [Display(Name = "Caller Phone Number (Optional)")]
    public string? CallerNumber { get; set; }

    [Required(ErrorMessage = "Please select who the caller claimed to be.")]
    [StringLength(100, ErrorMessage = "Claimed identity cannot exceed 100 characters.")]
    [Display(Name = "Organization / Person Impersonated")]
    public string ClaimedIdentity { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please select what the caller demanded.")]
    [StringLength(150, ErrorMessage = "Demanded action cannot exceed 150 characters.")]
    [Display(Name = "What the Caller Demanded")]
    public string DemandedAction { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please provide a description or transcript of the call.")]
    [StringLength(2000, ErrorMessage = "Call description cannot exceed 2000 characters.")]
    [Display(Name = "Call Description or Transcript")]
    public string CallSummary { get; set; } = string.Empty;

    [Range(0.0, 999999999.99, ErrorMessage = "Approximate amount lost must be non-negative.")]
    [Display(Name = "Approximate Amount Lost (₹, Optional)")]
    public decimal? AmountLost { get; set; }
}
