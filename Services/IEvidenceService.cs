
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace CrimeTrackAI.Services;

/// <summary>
/// Represents the result of an evidence upload operation.
/// </summary>
public class EvidenceUploadResult
{
    public bool IsSuccess { get; set; }

    public string? ErrorMessage { get; set; }

    public string? StoredFilePath { get; set; }

    public string? StoredFileName { get; set; }

    public string? OriginalFileName { get; set; }

    public string? FileType { get; set; }

    public long FileSizeBytes { get; set; }
}

/// <summary>
/// Contract for secure evidence validation, storage and retrieval.
/// </summary>
public interface IEvidenceService
{
    // Maximum allowed upload size: 10 MB
    public const long MaxFileSizeBytes = 10 * 1024 * 1024;

    /// <summary>
    /// Allowed evidence file extensions.
    /// </summary>
    public static string[] AllowedExtensions =>
        new[] { ".jpg", ".jpeg", ".png", ".pdf" };

    /// <summary>
    /// Validates file size, extension and binary signature.
    /// </summary>
    Task<(bool IsValid, string? ErrorMessage)>
        ValidateEvidenceAsync(IFormFile file);

    /// <summary>
    /// Validates and saves evidence outside wwwroot.
    /// </summary>
    Task<EvidenceUploadResult> SaveEvidenceAsync(IFormFile file);

    /// <summary>
    /// Resolves a verified physical file path.
    /// </summary>
    string? GetPhysicalPath(string relativePath);

    /// <summary>
    /// Checks whether a stored evidence file exists.
    /// </summary>
    bool FileExists(string relativePath);

    /// <summary>
    /// Deletes an evidence file from storage.
    /// </summary>
    bool DeleteEvidence(string relativePath);
}
