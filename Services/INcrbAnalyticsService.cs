using System.Threading;
using System.Threading.Tasks;
using CrimeTrackAI.Models;

namespace CrimeTrackAI.Services;

/// <summary>
/// Contract for retrieving separated Official NCRB Reference Data and
/// live CrimeTrackAI LocalDB prototype analytics.
/// </summary>
public interface INcrbAnalyticsService
{
    /// <summary>
    /// Retrieves the complete Admin NCRB Analytics ViewModel combining
    /// official NCRB reference data (with optional filters) and live
    /// CrimeTrackAI LocalDB platform metrics in separate properties.
    /// </summary>
    Task<NcrbAnalyticsViewModel> GetAnalyticsDashboardAsync(
        int? selectedYear = null,
        string? selectedState = null,
        string? selectedCategory = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads official NCRB reference statistics from the read-only JSON dataset.
    /// </summary>
    Task<NcrbReferenceDataset> LoadOfficialNcrbDataAsync(
        int? selectedYear = null,
        string? selectedState = null,
        string? selectedCategory = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Computes live operational analytics strictly from CrimeTrackAI's LocalDB.
    /// </summary>
    Task<PlatformCrimeAnalytics> GetPlatformAnalyticsAsync(
        CancellationToken cancellationToken = default);
}
