using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CrimeTrackAI.Models;

public class CrimeReport
{
    [Key]
    public int Id { get; set; }

    [Required(ErrorMessage = "Citizen reference is required.")]
    [Display(Name = "Citizen")]
    public int CitizenId { get; set; }

    [ForeignKey(nameof(CitizenId))]
    public Citizen? Citizen { get; set; }

    [Required(ErrorMessage = "Crime Type is required.")]
    [StringLength(50, ErrorMessage = "Crime Type cannot exceed 50 characters.")]
    [Display(Name = "Crime Type")]
    public string CrimeType { get; set; } = string.Empty;

    [Required(ErrorMessage = "Incident Description is required.")]
    [StringLength(2000, ErrorMessage = "Description cannot exceed 2000 characters.")]
    public string Description { get; set; } = string.Empty;

    [Required(ErrorMessage = "Incident Location is required.")]
    [StringLength(200, ErrorMessage = "Location cannot exceed 200 characters.")]
    [Display(Name = "Incident Location")]
    public string IncidentLocation { get; set; } = string.Empty;

    [Required(ErrorMessage = "Incident Date is required.")]
    [DataType(DataType.Date)]
    [Display(Name = "Incident Date")]
    public DateTime IncidentDate { get; set; }

    [StringLength(500, ErrorMessage = "File path cannot exceed 500 characters.")]
    [Display(Name = "Evidence Attachment")]
    public string? EvidenceFilePath { get; set; }

    [Required]
    [StringLength(30)]
    public string Status { get; set; } = "Complaint Received";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation property: One CrimeReport has many Evidence records
    public ICollection<Evidence> Evidences { get; set; } = new List<Evidence>();

    // Assignment relationship: One complaint can be assigned to only one police officer at a time
    [Display(Name = "Assigned Police Officer")]
    public int? AssignedPoliceOfficerId { get; set; }

    [ForeignKey(nameof(AssignedPoliceOfficerId))]
    public PoliceOfficer? AssignedPoliceOfficer { get; set; }
}