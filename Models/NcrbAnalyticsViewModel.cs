using System;
using System.Collections.Generic;

namespace CrimeTrackAI.Models;

/// <summary>
/// Top-level ViewModel for the Admin NCRB Crime Analytics Dashboard.
/// Strictly separates Official NCRB Reference Data from live CrimeTrackAI
/// LocalDB prototype analytics.
/// </summary>
public class NcrbAnalyticsViewModel
{
    public NcrbReferenceDataset OfficialNcrbData { get; set; } = new();

    public PlatformCrimeAnalytics PlatformAnalytics { get; set; } = new();

    public int? SelectedYear { get; set; }

    public string? SelectedState { get; set; }

    public string? SelectedCategory { get; set; }
}

/// <summary>
/// Container for official National Crime Records Bureau (NCRB) reference data
/// loaded from App_Data/NcrbData/ncrb_reference_data.json.
/// </summary>
public class NcrbReferenceDataset
{
    public NcrbSourceMetadata Metadata { get; set; } = new();

    public List<NcrbStateCrimeStat> StateWiseStats { get; set; } = new();

    public List<NcrbCategoryCrimeStat> CategoryWiseStats { get; set; } = new();

    public List<NcrbYearTrendStat> YearWiseTrends { get; set; } = new();

    public List<int> AvailableYears { get; set; } = new();

    public List<string> AvailableStates { get; set; } = new();

    public List<string> AvailableCategories { get; set; } = new();
}

/// <summary>
/// Source attribution and verification metadata for official NCRB datasets.
/// </summary>
public class NcrbSourceMetadata
{
    public string SourceName { get; set; } = "National Crime Records Bureau (NCRB), Ministry of Home Affairs, Government of India";

    public string PublicationTitle { get; set; } = "Crime in India";

    public int? PublicationYear { get; set; }

    public string SourceUrl { get; set; } = "https://ncrb.gov.in";

    public string LicenseAttribution { get; set; } = "Government Open Data License - India (GODL)";

    public string VerificationStatus { get; set; } = "Awaiting Official NCRB Data Import";

    public bool IsOfficialDataLoaded { get; set; }
}

/// <summary>
/// State/UT-level crime statistics from an official NCRB dataset.
/// </summary>
public class NcrbStateCrimeStat
{
    public string StateName { get; set; } = string.Empty;

    public int Year { get; set; }

    public string? Category { get; set; }

    public long TotalCases { get; set; }

    public double? CrimeRatePerLakh { get; set; }
}

/// <summary>
/// Crime-head / category-level statistics from an official NCRB dataset.
/// </summary>
public class NcrbCategoryCrimeStat
{
    public string CategoryName { get; set; } = string.Empty;

    public int Year { get; set; }

    public long TotalCases { get; set; }

    public double? PercentageShare { get; set; }
}

/// <summary>
/// Multi-year national or filtered crime trend entry from an official NCRB dataset.
/// </summary>
public class NcrbYearTrendStat
{
    public int Year { get; set; }

    public long TotalIpcCases { get; set; }

    public long TotalCyberCrimeCases { get; set; }

    public long TotalReportedCases { get; set; }
}

/// <summary>
/// Live operational analytics computed solely from CrimeTrackAI's LocalDB
/// prototype database. Never represented as official NCRB statistics.
/// </summary>
public class PlatformCrimeAnalytics
{
    public bool IsSimulatedPrototypeData { get; set; } = true;

    public string Disclaimer { get; set; } =
        "Simulated CrimeTrackAI prototype data from LocalDB. Not official NCRB statistics.";

    public int TotalCrimeReports { get; set; }

    public int TotalCyberFraudReports { get; set; }

    public int TotalCitizens { get; set; }

    public int TotalPoliceOfficers { get; set; }

    public int ActivePoliceOfficers { get; set; }

    public int UnassignedComplaints { get; set; }

    public List<PlatformCategoryCount> CategoryBreakdown { get; set; } = new();

    public List<PlatformStatusCount> StatusBreakdown { get; set; } = new();

    public List<PlatformMonthlyCount> MonthlyTrend { get; set; } = new();

    public List<PlatformCategoryCount> CyberFraudTypeBreakdown { get; set; } = new();
}

public class PlatformCategoryCount
{
    public string Category { get; set; } = string.Empty;

    public int Count { get; set; }
}

public class PlatformStatusCount
{
    public string Status { get; set; } = string.Empty;

    public int Count { get; set; }
}

public class PlatformMonthlyCount
{
    public string MonthLabel { get; set; } = string.Empty;

    public int Year { get; set; }

    public int Month { get; set; }

    public int Count { get; set; }
}
