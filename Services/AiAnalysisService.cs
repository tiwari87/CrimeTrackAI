using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrimeTrackAI.Services;

/// <summary>
/// Server-side AI analysis service supporting Google Gemini REST API with
/// automatic deterministic C# heuristic fallback when no API key is configured,
/// the API is unavailable, a timeout occurs, or response validation fails.
/// </summary>
public class AiAnalysisService : IAiAnalysisService
{
    private readonly HttpClient _httpClient;
    private readonly AiSettings _settings;
    private readonly ILogger<AiAnalysisService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly HashSet<string> AllowedLevels = new(StringComparer.OrdinalIgnoreCase)
    {
        "High",
        "Medium",
        "Low"
    };

    // PII scrubbing patterns applied before sending any text to external AI APIs
    private static readonly Regex EmailRegex = new(
        @"[a-zA-Z0-9._%+\-]+@[a-zA-Z0-9.\-]+\.[a-zA-Z]{2,}",
        RegexOptions.Compiled);

    private static readonly Regex PhoneRegex = new(
        @"(?:\+?\d{1,3}[\s\-]?)?\b\d{10,12}\b",
        RegexOptions.Compiled);

    private static readonly Regex UpiHandleRegex = new(
        @"\b[a-zA-Z0-9._\-]{2,}@[a-zA-Z]{2,}\b",
        RegexOptions.Compiled);

    private static readonly Regex LongDigitsRegex = new(
        @"\b\d{9,18}\b",
        RegexOptions.Compiled);

    // Weighted keyword lexicon for deterministic local category prediction
    private static readonly Dictionary<string, string[]> CategoryKeywords = new(StringComparer.Ordinal)
    {
        ["Cyber Crime / Online Fraud"] = new[]
        {
            "phishing", "otp", "upi", "hacked", "hack", "cyber", "malware", "ransomware",
            "password", "social media", "instagram", "facebook", "whatsapp", "email scam",
            "link", "apk", "remote access", "anydesk", "teamviewer", "online fraud",
            "cyberbullying", "sim swap", "netbanking", "crypto", "website"
        },
        ["Financial Fraud / Cheating"] = new[]
        {
            "fraud", "scam", "cheated", "cheating", "money", "bank", "loan", "credit card",
            "debit card", "atm", "transaction", "investment", "ponzi", "fake cheque",
            "embezzlement", "forged", "forgery", "duped", "payment", "refund", "extortion"
        },
        ["Theft / Burglary"] = new[]
        {
            "stolen", "theft", "steal", "burglary", "robbery", "robbed", "snatched",
            "pickpocket", "break-in", "broke into", "missing bike", "missing car",
            "vehicle stolen", "motorcycle", "mobile stolen", "wallet", "jewelry", "cash stolen"
        },
        ["Physical Assault / Violence"] = new[]
        {
            "assault", "attacked", "beaten", "hit", "punch", "slap", "knife", "weapon",
            "injured", "injury", "blood", "bleeding", "fight", "violence", "threatened to kill",
            "kidnap", "abducted", "stabbed", "shot", "hurt"
        },
        ["Harassment / Stalking"] = new[]
        {
            "harass", "harassment", "stalking", "stalked", "following me", "eve teasing",
            "blackmail", "intimidat", "abuse", "abusive", "threat", "threatening",
            "unwanted calls", "repeated messages", "bullying", "domestic"
        },
        ["Vandalism / Property Damage"] = new[]
        {
            "vandalism", "damaged", "damage", "destroyed", "broken window", "graffiti",
            "arson", "fire", "smashed", "property", "car scratched", "trespass", "mischief"
        },
        ["Missing Person"] = new[]
        {
            "missing", "disappeared", "not returned", "cannot find", "lost child",
            "runaway", "last seen", "untraceable", "went missing", "kidnapped"
        },
        ["Narcotics / Contraband"] = new[]
        {
            "drugs", "narcotics", "ganja", "marijuana", "cocaine", "heroin", "smuggling",
            "contraband", "peddler", "substance", "illegal liquor", "opium", "weed"
        }
    };

    public AiAnalysisService(
        HttpClient httpClient,
        IOptions<AiSettings> settings,
        ILogger<AiAnalysisService> logger)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<CrimeCategoryPredictionResult> PredictCrimeCategoryAsync(
        string description,
        CancellationToken cancellationToken = default)
    {
        var sanitizedInput = NormalizeAndLimitInput(description);
        if (string.IsNullOrWhiteSpace(sanitizedInput))
        {
            return new CrimeCategoryPredictionResult
            {
                SuggestedCategory = "Other Incident",
                ConfidenceLevel = "Low",
                ConfidenceScore = 0.0,
                Explanation = "No description text was provided for analysis.",
                Source = "Local Heuristic Fallback"
            };
        }

        if (IsGeminiConfigured())
        {
            try
            {
                var scrubbedText = ScrubPii(sanitizedInput);
                var prompt = BuildCategoryPredictionPrompt(scrubbedText);
                var jsonResponse = await CallGeminiAsync(prompt, cancellationToken);

                if (!string.IsNullOrWhiteSpace(jsonResponse))
                {
                    var parsed = JsonSerializer.Deserialize<GeminiCategoryDto>(jsonResponse, JsonOptions);
                    if (parsed != null && IsValidCategory(parsed.SuggestedCategory))
                    {
                        return new CrimeCategoryPredictionResult
                        {
                            SuggestedCategory = NormalizeCanonicalCategory(parsed.SuggestedCategory!),
                            ConfidenceLevel = NormalizeLevel(parsed.ConfidenceLevel, "Medium"),
                            ConfidenceScore = Math.Clamp(parsed.ConfidenceScore ?? 0.75, 0.0, 1.0),
                            Explanation = SafeTrim(parsed.Explanation, 400, "Suggested based on incident description patterns."),
                            ImportantKeywords = NormalizeKeywordList(parsed.ImportantKeywords, 6),
                            Source = "Google Gemini",
                            IsAdvisoryOnly = true
                        };
                    }

                    _logger.LogWarning("Gemini category prediction returned invalid schema; using local fallback.");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Gemini category prediction failed; falling back to local heuristic.");
            }
        }

        return PredictCategoryLocally(sanitizedInput);
    }

    public async Task<CrimeDescriptionAnalysisResult> AnalyzeCrimeDescriptionAsync(
        string description,
        string? currentCategory = null,
        CancellationToken cancellationToken = default)
    {
        var sanitizedInput = NormalizeAndLimitInput(description);
        if (string.IsNullOrWhiteSpace(sanitizedInput))
        {
            return new CrimeDescriptionAnalysisResult
            {
                SuggestedCategory = IsValidCategory(currentCategory) ? currentCategory! : "Other Incident",
                UrgencyLevel = "Low",
                Explanation = "No description text was available to analyze.",
                Source = "Local Heuristic Fallback"
            };
        }

        if (IsGeminiConfigured())
        {
            try
            {
                var scrubbedText = ScrubPii(sanitizedInput);
                var prompt = BuildDescriptionAnalysisPrompt(scrubbedText, currentCategory);
                var jsonResponse = await CallGeminiAsync(prompt, cancellationToken);

                if (!string.IsNullOrWhiteSpace(jsonResponse))
                {
                    var parsed = JsonSerializer.Deserialize<GeminiDescriptionDto>(jsonResponse, JsonOptions);
                    if (parsed != null && !string.IsNullOrWhiteSpace(parsed.Explanation))
                    {
                        var category = IsValidCategory(parsed.SuggestedCategory)
                            ? NormalizeCanonicalCategory(parsed.SuggestedCategory!)
                            : PredictCategoryLocally(sanitizedInput).SuggestedCategory;

                        return new CrimeDescriptionAnalysisResult
                        {
                            SuggestedCategory = category,
                            UrgencyLevel = NormalizeLevel(parsed.UrgencyLevel, "Medium"),
                            Explanation = SafeTrim(parsed.Explanation, 500, "Preliminary AI summary generated."),
                            KeyObservations = NormalizeKeywordList(parsed.KeyObservations, 5, 160),
                            ImportantKeywords = NormalizeKeywordList(parsed.ImportantKeywords, 8),
                            SuggestedNextSteps = NormalizeKeywordList(parsed.SuggestedNextSteps, 4, 160),
                            Source = "Google Gemini",
                            IsAdvisoryOnly = true
                        };
                    }

                    _logger.LogWarning("Gemini description analysis returned invalid schema; using local fallback.");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Gemini description analysis failed; falling back to local heuristic.");
            }
        }

        return AnalyzeDescriptionLocally(sanitizedInput, currentCategory);
    }

    public async Task<SuspiciousCallAnalysisResult> AnalyzeSuspiciousCallAsync(
        SuspiciousCallAnalysisRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request == null)
        {
            return new SuspiciousCallAnalysisResult
            {
                RiskLevel = "Low",
                RiskScore = 0,
                Explanation = "No call details were provided.",
                SafetyGuidance = GetDefaultSafetyGuidance(),
                Source = "Local Heuristic Fallback"
            };
        }

        var summary = NormalizeAndLimitInput(request.CallSummary);
        var claimedIdentity = SafeTrim(request.ClaimedIdentity, 100, string.Empty);
        var demandedAction = SafeTrim(request.DemandedAction, 150, string.Empty);

        if (string.IsNullOrWhiteSpace(summary) &&
            string.IsNullOrWhiteSpace(claimedIdentity) &&
            string.IsNullOrWhiteSpace(demandedAction))
        {
            return new SuspiciousCallAnalysisResult
            {
                RiskLevel = "Low",
                RiskScore = 0,
                Explanation = "Please provide details about what the caller said or requested.",
                SafetyGuidance = GetDefaultSafetyGuidance(),
                Source = "Local Heuristic Fallback"
            };
        }

        if (IsGeminiConfigured())
        {
            try
            {
                var scrubbedSummary = ScrubPii(summary);
                var prompt = BuildSuspiciousCallPrompt(claimedIdentity, demandedAction, scrubbedSummary);
                var jsonResponse = await CallGeminiAsync(prompt, cancellationToken);

                if (!string.IsNullOrWhiteSpace(jsonResponse))
                {
                    var parsed = JsonSerializer.Deserialize<GeminiCallDto>(jsonResponse, JsonOptions);
                    if (parsed != null && !string.IsNullOrWhiteSpace(parsed.Explanation))
                    {
                        var riskLevel = NormalizeLevel(parsed.RiskLevel, "Medium");
                        var riskScore = Math.Clamp(parsed.RiskScore ?? (riskLevel == "High" ? 80 : riskLevel == "Medium" ? 50 : 20), 0, 100);
                        var guidance = NormalizeKeywordList(parsed.SafetyGuidance, 5, 180);

                        return new SuspiciousCallAnalysisResult
                        {
                            RiskLevel = riskLevel,
                            RiskScore = riskScore,
                            Explanation = SafeTrim(parsed.Explanation, 450, "Call risk evaluated based on common scam patterns."),
                            RedFlagsDetected = NormalizeKeywordList(parsed.RedFlagsDetected, 6, 120),
                            ImportantKeywords = NormalizeKeywordList(parsed.ImportantKeywords, 6),
                            SafetyGuidance = guidance.Count > 0 ? guidance : GetDefaultSafetyGuidance(),
                            ShouldRecommendReporting = riskScore >= 50 || riskLevel.Equals("High", StringComparison.OrdinalIgnoreCase),
                            Source = "Google Gemini",
                            IsAdvisoryOnly = true
                        };
                    }

                    _logger.LogWarning("Gemini suspicious call analysis returned invalid schema; using local fallback.");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Gemini suspicious call analysis failed; falling back to local heuristic.");
            }
        }

        return AnalyzeSuspiciousCallLocally(claimedIdentity, demandedAction, summary);
    }

    // ── Google Gemini REST Client ─────────────────────────────────────────────────

    private bool IsGeminiConfigured()
    {
        return string.Equals(_settings.Provider, "GoogleGemini", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(_settings.ApiKey)
            && !string.IsNullOrWhiteSpace(_settings.Endpoint)
            && !string.IsNullOrWhiteSpace(_settings.Model);
    }

    private async Task<string?> CallGeminiAsync(string prompt, CancellationToken cancellationToken)
    {
        var baseUrl = _settings.Endpoint.TrimEnd('/');
        var model = _settings.Model.Trim();
        var requestUri = $"{baseUrl}/{Uri.EscapeDataString(model)}:generateContent";

        var payload = new
        {
            contents = new[]
            {
                new
                {
                    parts = new[]
                    {
                        new { text = prompt }
                    }
                }
            },
            generationConfig = new
            {
                temperature = 0.2,
                responseMimeType = "application/json"
            }
        };

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, requestUri)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        // Pass API key via header rather than URL query string so it is never logged in URLs
        httpRequest.Headers.Add("x-goog-api-key", _settings.ApiKey);

        var timeoutSeconds = Math.Clamp(_settings.TimeoutSeconds, 5, 60);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            using var response = await _httpClient.SendAsync(httpRequest, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                var (errorStatus, errorMessage) = await TryReadSafeGeminiErrorAsync(response, timeoutCts.Token);
                _logger.LogWarning(
                    "Gemini API returned HTTP {StatusCode} (Model: {Model}, Status: {ErrorStatus}, Message: {ErrorMessage}).",
                    (int)response.StatusCode, model, errorStatus, errorMessage);
                return null;
            }

            var rawBody = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            if (string.IsNullOrWhiteSpace(rawBody))
            {
                return null;
            }

            using var doc = JsonDocument.Parse(rawBody);
            if (!doc.RootElement.TryGetProperty("candidates", out var candidates) ||
                candidates.GetArrayLength() == 0)
            {
                return null;
            }

            var firstCandidate = candidates[0];
            if (!firstCandidate.TryGetProperty("content", out var content) ||
                !content.TryGetProperty("parts", out var parts) ||
                parts.GetArrayLength() == 0)
            {
                return null;
            }

            var text = parts[0].GetProperty("text").GetString();
            return StripMarkdownCodeFence(text);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                "Gemini API request timed out after {TimeoutSeconds}s (Model: {Model}); falling back to local heuristic.",
                timeoutSeconds, model);
            return null;
        }
    }

    private static async Task<(string Status, string Message)> TryReadSafeGeminiErrorAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(body))
            {
                return ("Unknown", "Empty error response.");
            }

            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var errorObj))
            {
                var status = errorObj.TryGetProperty("status", out var statusProp)
                    ? SafeTrim(statusProp.GetString(), 60, "Unknown")
                    : "Unknown";

                var message = errorObj.TryGetProperty("message", out var msgProp)
                    ? SafeTrim(msgProp.GetString(), 200, "No error message provided.")
                    : "No error message provided.";

                return (status, message);
            }
        }
        catch
        {
            // Ignore malformed error payloads; return safe generic summary
        }

        return ("Unknown", "Unable to parse Gemini error response.");
    }

    // ── Prompts ───────────────────────────────────────────────────────────────────

    private static string BuildCategoryPredictionPrompt(string scrubbedDescription)
    {
        var categories = string.Join(", ", IAiAnalysisService.CanonicalCrimeCategories);
        return
            "You are an advisory crime-report triage assistant. " +
            $"Choose exactly ONE category from this list: [{categories}]. " +
            "Return valid JSON only with keys: " +
            "\"suggestedCategory\" (string from the list), " +
            "\"confidenceLevel\" (\"High\", \"Medium\", or \"Low\"), " +
            "\"confidenceScore\" (number 0.0 to 1.0), " +
            "\"explanation\" (concise 1-2 sentence reason), " +
            "\"importantKeywords\" (array of up to 5 short keywords). " +
            $"Incident description (PII redacted): {scrubbedDescription}";
    }

    private static string BuildDescriptionAnalysisPrompt(string scrubbedDescription, string? currentCategory)
    {
        var categories = string.Join(", ", IAiAnalysisService.CanonicalCrimeCategories);
        return
            "You are an advisory assistant helping a police officer review a crime complaint. " +
            "Do not invent facts not present in the text. Return valid JSON only with keys: " +
            $"\"suggestedCategory\" (one of [{categories}]), " +
            "\"urgencyLevel\" (\"High\", \"Medium\", or \"Low\"), " +
            "\"explanation\" (concise objective summary of the report), " +
            "\"keyObservations\" (array of up to 4 factual observations from the text), " +
            "\"importantKeywords\" (array of up to 6 keywords), " +
            "\"suggestedNextSteps\" (array of up to 3 general investigative verification steps). " +
            $"Reported category: {currentCategory ?? "Unspecified"}. " +
            $"Incident description (PII redacted): {scrubbedDescription}";
    }

    private static string BuildSuspiciousCallPrompt(string claimedIdentity, string demandedAction, string scrubbedSummary)
    {
        return
            "You are a cyber-fraud awareness assistant evaluating a user's description of a suspicious phone call. " +
            "Return valid JSON only with keys: " +
            "\"riskLevel\" (\"High\", \"Medium\", or \"Low\"), " +
            "\"riskScore\" (integer 0 to 100), " +
            "\"explanation\" (concise 1-2 sentence assessment), " +
            "\"redFlagsDetected\" (array of up to 5 scam indicators found), " +
            "\"importantKeywords\" (array of up to 5 keywords), " +
            "\"safetyGuidance\" (array of up to 4 practical safety steps). " +
            $"Claimed caller identity: {claimedIdentity}. " +
            $"Action demanded by caller: {demandedAction}. " +
            $"Call summary (PII redacted): {scrubbedSummary}";
    }

    // ── Deterministic Local C# Fallbacks ──────────────────────────────────────────

    private static CrimeCategoryPredictionResult PredictCategoryLocally(string description)
    {
        var lower = description.ToLowerInvariant();
        string bestCategory = "Other Incident";
        int bestMatches = 0;
        var matchedKeywords = new List<string>();

        foreach (var kvp in CategoryKeywords)
        {
            var hits = kvp.Value.Where(kw => lower.Contains(kw, StringComparison.Ordinal)).ToList();
            if (hits.Count > bestMatches)
            {
                bestMatches = hits.Count;
                bestCategory = kvp.Key;
                matchedKeywords = hits;
            }
        }

        var (confidenceLevel, score) = bestMatches switch
        {
            >= 3 => ("High", 0.85),
            2 => ("Medium", 0.65),
            1 => ("Low", 0.45),
            _ => ("Low", 0.25)
        };

        var explanation = bestMatches > 0
            ? $"Matched {bestMatches} indicator(s) associated with \"{bestCategory}\"."
            : "No specific category keywords matched; defaulted to \"Other Incident\".";

        return new CrimeCategoryPredictionResult
        {
            SuggestedCategory = bestCategory,
            ConfidenceLevel = confidenceLevel,
            ConfidenceScore = score,
            Explanation = explanation,
            ImportantKeywords = matchedKeywords.Take(6).ToList(),
            Source = "Local Heuristic Fallback",
            IsAdvisoryOnly = true
        };
    }

    private static CrimeDescriptionAnalysisResult AnalyzeDescriptionLocally(string description, string? currentCategory)
    {
        var prediction = PredictCategoryLocally(description);
        var lower = description.ToLowerInvariant();

        var highUrgencyTerms = new[] { "weapon", "knife", "gun", "blood", "injured", "kidnap", "missing", "ongoing", "threat", "kill", "urgent", "otp", "live" };
        var mediumUrgencyTerms = new[] { "stolen", "fraud", "scam", "harass", "damaged", "money", "upi", "bank" };

        var urgencyHits = highUrgencyTerms.Where(t => lower.Contains(t, StringComparison.Ordinal)).ToList();
        var mediumHits = mediumUrgencyTerms.Where(t => lower.Contains(t, StringComparison.Ordinal)).ToList();

        var urgencyLevel = urgencyHits.Count > 0 ? "High"
            : mediumHits.Count > 0 ? "Medium"
            : "Low";

        var observations = new List<string>();
        if (urgencyHits.Count > 0)
        {
            observations.Add($"Urgency indicators detected: {string.Join(", ", urgencyHits.Take(4))}.");
        }
        if (lower.Contains("upi") || lower.Contains("bank") || lower.Contains("transaction") || lower.Contains("otp"))
        {
            observations.Add("Digital/financial transaction elements are mentioned in the report.");
        }
        if (lower.Contains("cctv") || lower.Contains("witness") || lower.Contains("photo") || lower.Contains("screenshot"))
        {
            observations.Add("Potential corroborating evidence (CCTV, witness, or screenshots) is referenced.");
        }
        if (!string.IsNullOrWhiteSpace(currentCategory) &&
            !string.Equals(currentCategory, prediction.SuggestedCategory, StringComparison.OrdinalIgnoreCase) &&
            prediction.ConfidenceScore >= 0.65)
        {
            observations.Add($"Text keywords strongly align with \"{prediction.SuggestedCategory}\" (filed under \"{currentCategory}\").");
        }
        if (observations.Count == 0)
        {
            observations.Add($"Description length: {description.Length} characters. Standard preliminary review recommended.");
        }

        var nextSteps = new List<string>
        {
            "Verify complainant statement and incident timeline.",
            "Check attached evidence files for corroboration."
        };
        if (urgencyLevel == "High")
        {
            nextSteps.Insert(0, "Prioritize immediate officer outreach due to high-urgency indicators.");
        }

        var combinedKeywords = prediction.ImportantKeywords
            .Concat(urgencyHits)
            .Concat(mediumHits)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToList();

        return new CrimeDescriptionAnalysisResult
        {
            SuggestedCategory = prediction.SuggestedCategory,
            UrgencyLevel = urgencyLevel,
            Explanation = $"Local heuristic analysis completed ({urgencyLevel} urgency). {prediction.Explanation}",
            KeyObservations = observations,
            ImportantKeywords = combinedKeywords,
            SuggestedNextSteps = nextSteps,
            Source = "Local Heuristic Fallback",
            IsAdvisoryOnly = true
        };
    }

    private static SuspiciousCallAnalysisResult AnalyzeSuspiciousCallLocally(
        string claimedIdentity,
        string demandedAction,
        string summary)
    {
        var combined = $"{claimedIdentity} {demandedAction} {summary}".ToLowerInvariant();
        var redFlags = new List<string>();
        var keywords = new List<string>();
        int score = 10;

        void CheckSignal(string[] terms, string flagLabel, int weight)
        {
            var hits = terms.Where(t => combined.Contains(t, StringComparison.Ordinal)).ToList();
            if (hits.Count > 0)
            {
                redFlags.Add(flagLabel);
                keywords.AddRange(hits);
                score += weight;
            }
        }

        CheckSignal(new[] { "otp", "pin", "cvv", "password", "passcode" }, "Request for sensitive credentials (OTP/PIN/CVV)", 35);
        CheckSignal(new[] { "anydesk", "teamviewer", "quicksupport", "screen share", "apk", "download app" }, "Request to install remote-access or unknown apps", 35);
        CheckSignal(new[] { "upi", "transfer", "pay now", "fine", "kyc fee", "processing fee", "gift card" }, "Demand for immediate money transfer or fee", 25);
        CheckSignal(new[] { "police", "cbi", "customs", "court", "arrest", "warrant", "digital arrest", "parcel" }, "Impersonation of law enforcement or government agency", 25);
        CheckSignal(new[] { "bank", "rbi", "kyc", "account block", "card block", "suspended" }, "Urgent bank/KYC account-suspension pretext", 20);
        CheckSignal(new[] { "lottery", "prize", "won", "jackpot", "refund", "cashback" }, "Unsolicited prize, lottery, or refund lure", 20);
        CheckSignal(new[] { "urgent", "immediately", "within 10 minutes", "right now", "do not disconnect" }, "Artificial urgency or pressure tactics", 15);

        score = Math.Clamp(score, 0, 100);
        var riskLevel = score >= 65 ? "High" : score >= 35 ? "Medium" : "Low";

        var explanation = redFlags.Count > 0
            ? $"Detected {redFlags.Count} common scam indicator(s), resulting in a {riskLevel} risk rating."
            : "No common scam-call keywords were detected, but always verify unknown callers independently.";

        return new SuspiciousCallAnalysisResult
        {
            RiskLevel = riskLevel,
            RiskScore = score,
            Explanation = explanation,
            RedFlagsDetected = redFlags.Take(6).ToList(),
            ImportantKeywords = keywords.Distinct(StringComparer.OrdinalIgnoreCase).Take(6).ToList(),
            SafetyGuidance = GetDefaultSafetyGuidance(),
            ShouldRecommendReporting = score >= 35,
            Source = "Local Heuristic Fallback",
            IsAdvisoryOnly = true
        };
    }

    // ── Helpers ───────────────────────────────────────────────────────────────────

    private string NormalizeAndLimitInput(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var trimmed = input.Trim();
        var maxLen = _settings.MaxInputLength > 0 ? _settings.MaxInputLength : 2000;
        return trimmed.Length > maxLen ? trimmed.Substring(0, maxLen) : trimmed;
    }

    private static string ScrubPii(string text)
    {
        var scrubbed = EmailRegex.Replace(text, "[REDACTED_EMAIL]");
        scrubbed = UpiHandleRegex.Replace(scrubbed, "[REDACTED_HANDLE]");
        scrubbed = PhoneRegex.Replace(scrubbed, "[REDACTED_PHONE]");
        scrubbed = LongDigitsRegex.Replace(scrubbed, "[REDACTED_NUMBER]");
        return scrubbed;
    }

    private static bool IsValidCategory(string? category)
    {
        return !string.IsNullOrWhiteSpace(category) &&
               IAiAnalysisService.CanonicalCrimeCategories.Any(c =>
                   string.Equals(c, category.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeCanonicalCategory(string category)
    {
        return IAiAnalysisService.CanonicalCrimeCategories.FirstOrDefault(c =>
            string.Equals(c, category.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Other Incident";
    }

    private static string NormalizeLevel(string? level, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(level) && AllowedLevels.Contains(level.Trim()))
        {
            return char.ToUpperInvariant(level.Trim()[0]) + level.Trim().Substring(1).ToLowerInvariant();
        }
        return fallback;
    }

    private static string SafeTrim(string? value, int maxLen, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }
        var trimmed = value.Trim();
        return trimmed.Length > maxLen ? trimmed.Substring(0, maxLen) : trimmed;
    }

    private static IReadOnlyList<string> NormalizeKeywordList(IEnumerable<string>? items, int maxItems, int maxItemLen = 60)
    {
        if (items == null)
        {
            return Array.Empty<string>();
        }

        return items
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .Select(s => s.Length > maxItemLen ? s.Substring(0, maxItemLen) : s)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(maxItems)
            .ToList();
    }

    private static string? StripMarkdownCodeFence(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        var trimmed = text.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewLine = trimmed.IndexOf('\n');
            if (firstNewLine >= 0)
            {
                trimmed = trimmed.Substring(firstNewLine + 1);
            }
            if (trimmed.EndsWith("```", StringComparison.Ordinal))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 3);
            }
        }
        return trimmed.Trim();
    }

    private static IReadOnlyList<string> GetDefaultSafetyGuidance() => new[]
    {
        "Never share OTPs, UPI PINs, CVV numbers, or banking passwords on a phone call.",
        "Hang up immediately if a caller threatens arrest or demands urgent money transfers.",
        "Verify claims by calling your bank or local police on an official number you look up yourself.",
        "Report cyber fraud or suspicious scam calls immediately on National Helpline 1930."
    };

    // Internal DTOs for strict deserialization of Gemini JSON output
    private sealed class GeminiCategoryDto
    {
        [JsonPropertyName("suggestedCategory")]
        public string? SuggestedCategory { get; set; }

        [JsonPropertyName("confidenceLevel")]
        public string? ConfidenceLevel { get; set; }

        [JsonPropertyName("confidenceScore")]
        public double? ConfidenceScore { get; set; }

        [JsonPropertyName("explanation")]
        public string? Explanation { get; set; }

        [JsonPropertyName("importantKeywords")]
        public List<string>? ImportantKeywords { get; set; }
    }

    private sealed class GeminiDescriptionDto
    {
        [JsonPropertyName("suggestedCategory")]
        public string? SuggestedCategory { get; set; }

        [JsonPropertyName("urgencyLevel")]
        public string? UrgencyLevel { get; set; }

        [JsonPropertyName("explanation")]
        public string? Explanation { get; set; }

        [JsonPropertyName("keyObservations")]
        public List<string>? KeyObservations { get; set; }

        [JsonPropertyName("importantKeywords")]
        public List<string>? ImportantKeywords { get; set; }

        [JsonPropertyName("suggestedNextSteps")]
        public List<string>? SuggestedNextSteps { get; set; }
    }

    private sealed class GeminiCallDto
    {
        [JsonPropertyName("riskLevel")]
        public string? RiskLevel { get; set; }

        [JsonPropertyName("riskScore")]
        public int? RiskScore { get; set; }

        [JsonPropertyName("explanation")]
        public string? Explanation { get; set; }

        [JsonPropertyName("redFlagsDetected")]
        public List<string>? RedFlagsDetected { get; set; }

        [JsonPropertyName("importantKeywords")]
        public List<string>? ImportantKeywords { get; set; }

        [JsonPropertyName("safetyGuidance")]
        public List<string>? SafetyGuidance { get; set; }
    }
}
