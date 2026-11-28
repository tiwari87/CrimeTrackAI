namespace CrimeTrackAI.Services;

/// <summary>
/// Configuration options for the AI Analysis Service, bound from the "AiSettings"
/// configuration section. Sensitive values such as ApiKey must be stored in
/// ASP.NET Core User Secrets (development) or environment variables (production).
/// </summary>
public class AiSettings
{
    public const string SectionName = "AiSettings";

    /// <summary>
    /// AI provider identifier (e.g., "GoogleGemini").
    /// </summary>
    public string Provider { get; set; } = "GoogleGemini";

    /// <summary>
    /// Model name used for inference (e.g., "gemini-3.5-flash-lite").
    /// </summary>
    public string Model { get; set; } = "gemini-3.5-flash-lite";

    /// <summary>
    /// Base REST endpoint URL for the configured AI provider.
    /// </summary>
    public string Endpoint { get; set; } = "https://generativelanguage.googleapis.com/v1beta/models";

    /// <summary>
    /// API key loaded from User Secrets or Environment Variables. Never commit to appsettings.json.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// HTTP request timeout in seconds for external AI API calls.
    /// </summary>
    public int TimeoutSeconds { get; set; } = 15;

    /// <summary>
    /// Maximum allowed character length for text sent to analysis.
    /// </summary>
    public int MaxInputLength { get; set; } = 2000;
}
