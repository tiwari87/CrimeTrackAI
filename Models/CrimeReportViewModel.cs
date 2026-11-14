using System;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace CrimeTrackAI.Models;

public class CrimeReportViewModel
{
    [Required(ErrorMessage = "Crime Type is required.")]
    [StringLength(50, ErrorMessage = "Crime Type cannot exceed 50 characters.")]
    [Display(Name = "Crime Type")]
    public string CrimeType { get; set; } = string.Empty;

    [Required(ErrorMessage = "Incident Description is required.")]
    [StringLength(2000, ErrorMessage = "Description cannot exceed 2000 characters.")]
    [Display(Name = "Incident Description")]
    public string Description { get; set; } = string.Empty;

    [Required(ErrorMessage = "Incident Location is required.")]
    [StringLength(200, ErrorMessage = "Location cannot exceed 200 characters.")]
    [Display(Name = "Incident Location")]
    public string IncidentLocation { get; set; } = string.Empty;

    [Required(ErrorMessage = "Incident Date is required.")]
    [DataType(DataType.Date)]
    [Display(Name = "Incident Date")]
    public DateTime IncidentDate { get; set; } = DateTime.Today;

    [Display(Name = "Evidence Attachment (Optional)")]
    public IFormFile? Evidence { get; set; }
}