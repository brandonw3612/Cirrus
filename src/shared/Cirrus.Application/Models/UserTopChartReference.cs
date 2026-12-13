using Cirrus.Models.Abstract;

namespace Cirrus.Application.Models;

/// <remarks>
/// Implements <see cref="ITopChart"/> so it can be navigated to and played like the network models.
/// </remarks>
public sealed record UserTopChartReference(
    ulong UserId,
    string Nickname,
    bool IsAccessible,
    long PlayedTrackCount
) : ITopChart;
