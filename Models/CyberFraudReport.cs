using System;
using System.ComponentModel.DataAnnotations;

namespace CrimeTrackAI.Models;

public class CyberFraudReport
{
    [Key]
    public int Id { get; set; }

    [Required(ErrorMessage = "Complaint Number is required.")]
    [StringLength(30, ErrorMessage = "Complaint Number cannot exceed 30 characters.")]
    public string ComplaintNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Victim Name is required.")]
    [StringLength(100, ErrorMessage = "Victim Name cannot exceed 100 characters.")]
    public string VictimName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Fraud Type is required.")]
    [StringLength(100, ErrorMessage = "Fraud Type cannot exceed 100 characters.")]
    public string FraudType { get; set; } = string.Empty;

    [Required(ErrorMessage = "Amount Lost is required.")]
    [Range(0.0, double.MaxValue, ErrorMessage = "Amount Lost must be non-negative.")]
    public decimal AmountLost { get; set; }

    [StringLength(1000, ErrorMessage = "Suspect Details cannot exceed 1000 characters.")]
    public string? SuspectDetails { get; set; }

    [Required(ErrorMessage = "Status is required.")]
    [StringLength(30, ErrorMessage = "Status cannot exceed 30 characters.")]
    public string Status { get; set; } = string.Empty;

    public DateTime ReportedAt { get; set; } = DateTime.Now;
}