using System;
using System.ComponentModel.DataAnnotations;

namespace CrimeTrackAI.Models;

public class FIR
{
    [Key]
    public int Id { get; set; }

    [Required(ErrorMessage = "FIR Number is required.")]
    [StringLength(30, ErrorMessage = "FIR Number cannot exceed 30 characters.")]
    public string FIRNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Crime Report ID is required.")]
    public int CrimeReportId { get; set; }

    [Required(ErrorMessage = "Police Officer ID is required.")]
    public int PoliceOfficerId { get; set; }

    public DateTime RegisteredDate { get; set; } = DateTime.Now;

    [Required(ErrorMessage = "Status is required.")]
    [StringLength(30, ErrorMessage = "Status cannot exceed 30 characters.")]
    public string Status { get; set; } = string.Empty;

    [Required(ErrorMessage = "Description is required.")]
    [StringLength(1000, ErrorMessage = "Description cannot exceed 1000 characters.")]
    public string Description { get; set; } = string.Empty;
}