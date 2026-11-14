using System;
using System.ComponentModel.DataAnnotations;

namespace CrimeTrackAI.Models;

public class Notification
{
    [Key]
    public int Id { get; set; }

    [Required(ErrorMessage = "Title is required.")]
    [StringLength(100, ErrorMessage = "Title cannot exceed 100 characters.")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Message is required.")]
    [StringLength(1000, ErrorMessage = "Message cannot exceed 1000 characters.")]
    public string Message { get; set; } = string.Empty;

    [Required(ErrorMessage = "Recipient Type is required.")]
    [StringLength(20, ErrorMessage = "Recipient Type cannot exceed 20 characters.")]
    public string RecipientType { get; set; } = string.Empty;

    public bool IsRead { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}