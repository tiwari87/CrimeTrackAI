using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CrimeTrackAI.Models;

public class Evidence
{
    [Key]
    public int Id { get; set; }

    [Required(ErrorMessage = "Crime Report ID is required.")]
    public int CrimeReportId { get; set; }

    [ForeignKey(nameof(CrimeReportId))]
    public CrimeReport? CrimeReport { get; set; }

    [Required(ErrorMessage = "File Name is required.")]
    [StringLength(200, ErrorMessage = "File Name cannot exceed 200 characters.")]
    public string FileName { get; set; } = string.Empty;

    [Required(ErrorMessage = "File Path is required.")]
    [StringLength(500, ErrorMessage = "File Path cannot exceed 500 characters.")]
    public string FilePath { get; set; } = string.Empty;

    [Required(ErrorMessage = "File Type is required.")]
    [StringLength(50, ErrorMessage = "File Type cannot exceed 50 characters.")]
    public string FileType { get; set; } = string.Empty;

    public DateTime UploadedAt { get; set; } = DateTime.Now;
}