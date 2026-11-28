using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CrimeTrackAI.Services;

/// <summary>
/// Contract for server-side AI-assisted crime analysis, category suggestion,
/// and suspicious call risk assessment. All outputs are strictly advisory
/// and must not be treated as verified facts or official classifications.
/// </summary>
public interface IAiAnalysisService
{
    /// <summary>
    /// Canonical crime categories matching the CrimeTrackAI reporting dropdown.
    /// </summary>
    public static IReadOnlyList<string> CanonicalCrimeCategories { get; } = new[]
    {
        "Theft / Burglary",
        "Physical Assault / Violence",
        "Harassment / Stalking",
        "Financial Fraud / Cheating",
        "Cyber Crime / Online Fraud",
        "Vandalism / Property Damage",
        "Missing Person",
        "Narcotics / Contraband",
        "Other Incident"
    };

    /// <summary>
    /// Analyzes a citizen's incident description and suggests the most likely crime category.
    /// </summary>
    Task<CrimeCategoryPredictionResult> PredictCrimeCategoryAsync(
        string description,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Analyzes a submitted crime description to extract investigative observations,
    /// keywords, and urgency indicators to assist reviewing officers.
    /// </summary>
    Task<CrimeDescriptionAnalysisResult> AnalyzeCrimeDescriptionAsync(
        string description,
        string? currentCategory = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Evaluates user-provided details of a suspicious or fake phone call for scam
    /// indicators, risk level, and citizen safety guidance.
    /// </summary>
    Task<SuspiciousCallAnalysisResult> AnalyzeSuspiciousCallAsync(
        SuspiciousCallAnalysisRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Strongly typed advisory result for crime category prediction.
/// </summary>
public class CrimeCategoryPredictionResult
{
    public string SuggestedCategory { get; set; } = "Other Incident";

    public string ConfidenceLevel { get; set; } = "Low";

    public double ConfidenceScore { get; set; }

    public string Explanation { get; set; } = string.Empty;

    public IReadOnlyList<string> ImportantKeywords { get; set; } = Array.Empty<string>();

    public string Source { get; set; } = "Local Heuristic Fallback";

    public bool IsAdvisoryOnly { get; set; } = true;

    public string AdvisoryNotice { get; set; } =
        "AI-generated suggestion for guidance only. Please review and select the most accurate category.";
}

/// <summary>
/// Strongly typed advisory result for police crime description analysis.
/// </summary>
public class CrimeDescriptionAnalysisResult
{
    public string SuggestedCategory { get; set; } = "Other Incident";

    public string UrgencyLevel { get; set; } = "Medium";

    public string Explanation { get; set; } = string.Empty;

    public IReadOnlyList<string> KeyObservations { get; set; } = Array.Empty<string>();

    public IReadOnlyList<string> ImportantKeywords { get; set; } = Array.Empty<string>();

    public IReadOnlyList<string> SuggestedNextSteps { get; set; } = Array.Empty<string>();

    public string Source { get; set; } = "Local Heuristic Fallback";

    public bool IsAdvisoryOnly { get; set; } = true;

    public string AdvisoryNotice { get; set; } =
        "AI-assisted preliminary observations only. Not an official investigative finding or legal classification.";
}

/// <summary>
/// Input payload for analyzing a suspicious or fake phone call.
/// </summary>
public class SuspiciousCallAnalysisRequest
{
    public string? ClaimedIdentity { get; set; }

    public string? DemandedAction { get; set; }

    public string CallSummary { get; set; } = string.Empty;
}

/// <summary>
/// Strongly typed advisory result for suspicious call risk assessment.
/// </summary>
public class SuspiciousCallAnalysisResult
{
    public string RiskLevel { get; set; } = "Low";

    public int RiskScore { get; set; }

    public string Explanation { get; set; } = string.Empty;

    public IReadOnlyList<string> RedFlagsDetected { get; set; } = Array.Empty<string>();

    public IReadOnlyList<string> ImportantKeywords { get; set; } = Array.Empty<string>();

    public IReadOnlyList<string> SafetyGuidance { get; set; } = Array.Empty<string>();

    public bool ShouldRecommendReporting { get; set; }

    public string Source { get; set; } = "Local Heuristic Fallback";

    public bool IsAdvisoryOnly { get; set; } = true;

    public string AdvisoryNotice { get; set; } =
        "Automated risk assessment based solely on user-submitted details. Does not intercept or monitor live calls.";
}
