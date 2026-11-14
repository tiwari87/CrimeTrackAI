using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace CrimeTrackAI.Services;

public class EvidenceService : IEvidenceService
{
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<EvidenceService> _logger;
    private readonly string _storageDirectory;

    // Binary file signatures (magic bytes) for tamper verification
    private static readonly Dictionary<string, List<byte[]>> FileSignatures = new(StringComparer.OrdinalIgnoreCase)
    {
        {
            ".jpeg", new List<byte[]> { new byte[] { 0xFF, 0xD8, 0xFF } }
        },
        {
            ".jpg", new List<byte[]> { new byte[] { 0xFF, 0xD8, 0xFF } }
        },
        {
            ".png", new List<byte[]> { new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A } }
        },
        {
            ".pdf", new List<byte[]> { new byte[] { 0x25, 0x50, 0x44, 0x46 } }
        }
    };

    public EvidenceService(IWebHostEnvironment environment, ILogger<EvidenceService> logger)
    {
        _environment = environment;
        _logger = logger;

        try
        {
            // Store evidence securely in App_Data/EvidenceUploads under ContentRootPath (outside wwwroot)
            _storageDirectory = Path.GetFullPath(Path.Combine(_environment.ContentRootPath, "App_Data", "EvidenceUploads"));

            if (!Directory.Exists(_storageDirectory))
            {
                Directory.CreateDirectory(_storageDirectory);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize or verify evidence upload storage directory.");
            throw;
        }
    }

    public Task<(bool IsValid, string? ErrorMessage)> ValidateEvidenceAsync(IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return Task.FromResult<(bool IsValid, string? ErrorMessage)>((false, "No evidence file was provided."));
        }

        // 1. File size enforcement (Max 10 MB)
        if (file.Length > IEvidenceService.MaxFileSizeBytes)
        {
            return Task.FromResult<(bool IsValid, string? ErrorMessage)>((false, "The evidence file exceeds the 10 MB size limit. Please upload a smaller file."));
        }

        // 2. Extension verification (case-insensitive)
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(extension) || !IEvidenceService.AllowedExtensions.Contains(extension))
        {
            return Task.FromResult<(bool IsValid, string? ErrorMessage)>((false, "Unsupported file format. Only JPG, JPEG, PNG, and PDF documents are permitted."));
        }

        // 3. Binary file signature (magic bytes) verification
        try
        {
            using var stream = file.OpenReadStream();
            using var reader = new BinaryReader(stream);

            // Read header bytes to match signature
            var headerBytes = reader.ReadBytes(16);

            if (!FileSignatures.TryGetValue(extension, out var signatures))
            {
                return Task.FromResult<(bool IsValid, string? ErrorMessage)>((false, "Unsupported file format."));
            }

            var signatureMatched = signatures.Any(sig => headerBytes.Take(sig.Length).SequenceEqual(sig));
            if (!signatureMatched)
            {
                _logger.LogWarning("File signature mismatch detected for uploaded file {FileName} with declared extension {Extension}.",
                    SanitizeFileName(file.FileName), extension);

                return Task.FromResult<(bool IsValid, string? ErrorMessage)>((false, "The file contents do not match its declared extension. The file may be corrupt or altered."));
            }

            return Task.FromResult<(bool IsValid, string? ErrorMessage)>((true, null));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Exception occurred while validating evidence file signature.");
            return Task.FromResult<(bool IsValid, string? ErrorMessage)>((false, "Unable to inspect the uploaded file. Please try uploading a valid document."));
        }
    }

    public async Task<EvidenceUploadResult> SaveEvidenceAsync(IFormFile file)
    {
        // 1. Validate file synchronously through the interface task signature
        var (isValid, errorMessage) = await ValidateEvidenceAsync(file);
        if (!isValid)
        {
            return new EvidenceUploadResult
            {
                IsSuccess = false,
                ErrorMessage = errorMessage
            };
        }

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var sanitizedOriginalName = SanitizeFileName(file.FileName);

        // 2. Generate random GUID filename (never use original filename for disk storage)
        var uniqueFileName = $"{Guid.NewGuid():N}{extension}";
        var relativePath = Path.Combine("App_Data", "EvidenceUploads", uniqueFileName).Replace('\\', '/');

        // Ensure target directory exists prior to write
        if (!Directory.Exists(_storageDirectory))
        {
            Directory.CreateDirectory(_storageDirectory);
        }

        var physicalPath = Path.Combine(_storageDirectory, uniqueFileName);

        try
        {
            // 3. Write file asynchronously to disk
            using (var fileStream = new FileStream(physicalPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await file.CopyToAsync(fileStream);
            }

            _logger.LogInformation("Evidence file securely stored: {UniqueFileName} ({SizeBytes} bytes).",
                uniqueFileName, file.Length);

            return new EvidenceUploadResult
            {
                IsSuccess = true,
                StoredFilePath = relativePath,
                StoredFileName = uniqueFileName,
                OriginalFileName = sanitizedOriginalName,
                FileType = extension,
                FileSizeBytes = file.Length
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save evidence file to disk.");

            // Clean up partial file if created
            if (File.Exists(physicalPath))
            {
                try { File.Delete(physicalPath); } catch { /* Ignore rollback delete failure */ }
            }

            return new EvidenceUploadResult
            {
                IsSuccess = false,
                ErrorMessage = "An unexpected error occurred while saving the evidence file. Please try again."
            };
        }
    }

    public string? GetPhysicalPath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return null;
        }

        // 1. Reject rooted paths and paths containing traversal sequences
        if (Path.IsPathRooted(relativePath) || relativePath.Contains(".."))
        {
            _logger.LogWarning("Rejected rooted or path-traversal input: {RelativePath}", relativePath);
            return null;
        }

        // 2. Extract single file name to prevent nested subfolder tampering
        var fileName = Path.GetFileName(relativePath);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        // 3. Resolve the full storage directory path
        var baseDir = Path.GetFullPath(_storageDirectory);

        // 4. Ensure trailing separator boundary for strict directory containment validation
        var baseDirWithSeparator = baseDir.EndsWith(Path.DirectorySeparatorChar.ToString())
            ? baseDir
            : baseDir + Path.DirectorySeparatorChar;

        // 5. Resolve candidate file path
        var candidatePath = Path.GetFullPath(Path.Combine(baseDir, fileName));

        // 6. Do not allow the storage directory itself as a file path
        if (candidatePath.Equals(baseDir, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // 7. Verify the candidate is strictly inside the storage directory boundary
        if (!candidatePath.StartsWith(baseDirWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Path boundary traversal attempt detected for path input: {RelativePath}", relativePath);
            return null;
        }

        return candidatePath;
    }

    public bool FileExists(string relativePath)
    {
        var physicalPath = GetPhysicalPath(relativePath);
        return physicalPath != null && File.Exists(physicalPath);
    }

    public bool DeleteEvidence(string relativePath)
    {
        try
        {
            var physicalPath = GetPhysicalPath(relativePath);
            if (physicalPath != null && File.Exists(physicalPath))
            {
                File.Delete(physicalPath);
                _logger.LogInformation("Deleted evidence file: {FileName}", Path.GetFileName(physicalPath));
                return true;
            }

            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting evidence file for relative path: {RelativePath}", relativePath);
            return false;
        }
    }

    private static string SanitizeFileName(string originalFileName)
    {
        if (string.IsNullOrWhiteSpace(originalFileName))
        {
            return "evidence_file";
        }

        var fileNameOnly = Path.GetFileName(originalFileName);
        var invalidChars = Path.GetInvalidFileNameChars();
        var sanitized = new string(fileNameOnly.Where(c => !invalidChars.Contains(c)).ToArray()).Trim();

        if (sanitized.Length > 100)
        {
            var ext = Path.GetExtension(sanitized);
            var nameWithoutExt = Path.GetFileNameWithoutExtension(sanitized);
            sanitized = nameWithoutExt.Substring(0, Math.Min(90, nameWithoutExt.Length)) + ext;
        }

        return string.IsNullOrWhiteSpace(sanitized) ? "evidence_file" : sanitized;
    }
}