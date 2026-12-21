using System.Runtime.InteropServices;
using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Business.Developer;
using Cirrus.Utilities;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace Cirrus.Services;

public enum UpdateSourceKind
{
    OfficialGitHub,
    CustomStaticMirror
}

public sealed record ResolvedUpdateSource(
    UpdateSourceKind Kind,
    string DisplayValue,
    string EndpointUrl,
    string FallbackDownloadBaseUrl);

/// <summary>
/// Velopack-backed software update service supporting the official GitHub repository
/// (<c>brandonw3612/Cirrus</c>) and custom static HTTP(S) mirrors via <see cref="SimpleWebSource"/>.
/// Supports in-place delta/full updates when installed via Velopack, and read-only feed
/// inspection with browser download fallback when running unpacked/debug builds.
/// </summary>
public sealed class VelopackSoftwareUpdateService : ISoftwareUpdateService
{
    public static readonly ResolvedUpdateSource DefaultSource = new(
        UpdateSourceKind.OfficialGitHub,
        AppEnvironment.GitHubRepoSlug,
        AppEnvironment.GitHubRepoUrl,
        $"{AppEnvironment.GitHubRepoUrl}/releases");

    public static readonly string[] PresetSources =
    [
        AppEnvironment.GitHubRepoSlug
    ];

    public bool IsInstalled => CreateManager(DefaultSource, includePrerelease: false).IsInstalled;

    public static bool TryResolveUpdateSource(string? rawInput, out ResolvedUpdateSource? resolved)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            resolved = null;
            return false;
        }

        var trimmed = rawInput.Trim();
        var canonical = trimmed.TrimEnd('/');

        if (string.Equals(canonical, AppEnvironment.GitHubRepoSlug, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(canonical, AppEnvironment.GitHubRepoUrl, StringComparison.OrdinalIgnoreCase))
        {
            resolved = DefaultSource;
            return true;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            Uri.CheckHostName(uri.Host) == UriHostNameType.Unknown)
        {
            resolved = null;
            return false;
        }

        var normalizedUrl = uri.ToString();
        if (!normalizedUrl.EndsWith('/'))
        {
            normalizedUrl += "/";
        }

        resolved = new ResolvedUpdateSource(
            UpdateSourceKind.CustomStaticMirror,
            normalizedUrl,
            normalizedUrl,
            normalizedUrl);
        return true;
    }

    public static ResolvedUpdateSource ResolveEffectiveUpdateSource(string? rawOverride = null)
    {
        var candidate = rawOverride ?? UserPreferenceService.GetService()?.General.UpdateSource;
        return TryResolveUpdateSource(candidate, out var resolved) && resolved is not null
            ? resolved
            : DefaultSource;
    }

    public async IAsyncEnumerable<ISoftwareUpdate> FetchUpdatesAsync(
        bool includePrerelease = false)
    {
        var result = await CheckForUpdatesAsync(includePrerelease);
        foreach (var update in result.Updates)
        {
            yield return update;
        }
    }

    public async Task<SoftwareUpdateCheckResult> CheckForUpdatesAsync(
        bool includePrerelease = false,
        string? updateSourceOverride = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var resolvedSource = ResolveEffectiveUpdateSource(updateSourceOverride);
        var isMirror = resolvedSource.Kind == UpdateSourceKind.CustomStaticMirror;
        var source = CreateSource(resolvedSource, includePrerelease);
        var manager = CreateManager(source);
        var architecture = GetDisplayArchitecture();

        if (manager.IsInstalled)
        {
            var updateInfo = await manager.CheckForUpdatesAsync();
            cancellationToken.ThrowIfCancellationRequested();

            if (updateInfo is null)
            {
                return SoftwareUpdateCheckResult.UpToDate;
            }

            var target = updateInfo.TargetFullRelease;
            if (!includePrerelease && target.Version.IsPrerelease)
            {
                return SoftwareUpdateCheckResult.UpToDate;
            }

            var downloadUrl = isMirror
                ? new Uri(new Uri(resolvedSource.FallbackDownloadBaseUrl, UriKind.Absolute), target.FileName).ToString()
                : resolvedSource.FallbackDownloadBaseUrl;

            var update = new VelopackSoftwareUpdate(
                target.Version,
                target.NotesMarkdown,
                downloadUrl,
                architecture,
                isUpdatable: true,
                isPrerelease: target.Version.IsPrerelease || (!isMirror && includePrerelease),
                updateInfo,
                includePrerelease,
                resolvedSource);

            return new SoftwareUpdateCheckResult(new ISoftwareUpdate[] { update }, HasUpdates: true);
        }

        // Unpackaged / local debug fallback: inspect the remote Velopack release feed directly
        // without throwing NotInstalledException.
        var logger = VelopackLocator.IsCurrentSet
            ? VelopackLocator.Current.Log
            : VelopackLocator.CreateDefaultForPlatform().Log;
        var feed = await source.GetReleaseFeed(
            logger,
            AppEnvironment.ApplicationName,
            AppEnvironment.VelopackChannel);
        cancellationToken.ThrowIfCancellationRequested();

        var fullAssets = feed.Assets
            .Where(a => a.Type == VelopackAssetType.Full && (includePrerelease || !a.Version.IsPrerelease))
            .OrderByDescending(static a => a.Version)
            .ToArray();

        if (fullAssets.Length == 0)
        {
            return SoftwareUpdateCheckResult.UpToDate;
        }

        var hasCurrentVersion = SemanticVersion.TryParse(AppEnvironment.ApplicationVersion, out var currentVersion);
        var updates = new List<ISoftwareUpdate>(fullAssets.Length);
        var hasUpdatable = false;

        foreach (var asset in fullAssets)
        {
            var isUpdatable = !hasCurrentVersion || asset.Version > currentVersion;
            if (isUpdatable) hasUpdatable = true;

            var downloadUrl = isMirror
                ? new Uri(new Uri(resolvedSource.FallbackDownloadBaseUrl, UriKind.Absolute), asset.FileName).ToString()
                : resolvedSource.FallbackDownloadBaseUrl;

            updates.Add(new VelopackSoftwareUpdate(
                asset.Version,
                asset.NotesMarkdown,
                downloadUrl,
                architecture,
                isUpdatable,
                asset.Version.IsPrerelease,
                updateInfo: null,
                includePrerelease,
                resolvedSource));
        }

        return new SoftwareUpdateCheckResult(updates, hasUpdatable);
    }

    public async Task DownloadAndApplyUpdateAsync(
        VelopackSoftwareUpdate update,
        Action<int>? onProgress = null,
        Action? beforeRestart = null,
        CancellationToken cancellationToken = default)
    {
        if (update.UpdateInfo is not { } updateInfo)
        {
            throw new InvalidOperationException("In-place updates are only supported for Velopack-installed builds.");
        }

        var manager = CreateManager(update.ResolvedSource, update.IncludePrerelease);
        await manager.DownloadUpdatesAsync(updateInfo, onProgress, cancellationToken);
        beforeRestart?.Invoke();
        manager.ApplyUpdatesAndRestart(updateInfo);
    }

    private static IUpdateSource CreateSource(ResolvedUpdateSource resolvedSource, bool includePrerelease) =>
        resolvedSource.Kind == UpdateSourceKind.CustomStaticMirror
            ? new SimpleWebSource(resolvedSource.EndpointUrl)
            : new GithubSource(resolvedSource.EndpointUrl, accessToken: null, prerelease: includePrerelease);

    private static UpdateManager CreateManager(ResolvedUpdateSource resolvedSource, bool includePrerelease) =>
        CreateManager(CreateSource(resolvedSource, includePrerelease));

    private static UpdateManager CreateManager(IUpdateSource source) =>
        new(source);

    private static string GetDisplayArchitecture() =>
        RuntimeInformation.ProcessArchitecture switch
        {
            System.Runtime.InteropServices.Architecture.Arm64 => "ARM64",
            System.Runtime.InteropServices.Architecture.X64 => "x64",
            var other => other.ToString()
        };
}

public sealed record SoftwareUpdateCheckResult(IReadOnlyList<ISoftwareUpdate> Updates, bool HasUpdates)
{
    public static SoftwareUpdateCheckResult UpToDate { get; } = new(Array.Empty<ISoftwareUpdate>(), false);
}

public sealed class VelopackSoftwareUpdate : ISoftwareUpdate
{
    private readonly SemanticVersion _semanticVersion;

    public VelopackSoftwareUpdate(
        SemanticVersion version,
        string? releaseNotes,
        string downloadUrl,
        string architecture,
        bool isUpdatable,
        bool isPrerelease,
        UpdateInfo? updateInfo,
        bool includePrerelease,
        ResolvedUpdateSource resolvedSource)
    {
        _semanticVersion = version;
        ShortVersion = version.ToString();
        LongVersion = version.ToFullString();
        ReleaseNotes = releaseNotes ?? string.Empty;
        DownloadUrl = downloadUrl;
        Architecture = architecture;
        IsUpdatable = isUpdatable;
        IsEnabled = isUpdatable;
        PublishedTime = DateTimeOffset.Now;
        Channels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            isPrerelease ? "Preview" : "Public"
        };
        UpdateInfo = updateInfo;
        IncludePrerelease = includePrerelease;
        ResolvedSource = resolvedSource;
    }

    public string ShortVersion { get; }
    public string LongVersion { get; }
    public bool IsUpdatable { get; }
    public string ReleaseNotes { get; }
    public string DownloadUrl { get; }
    public ISet<string> Channels { get; }
    public DateTimeOffset PublishedTime { get; }
    public bool IsEnabled { get; }
    public string Architecture { get; }

    public UpdateInfo? UpdateInfo { get; }
    public bool IncludePrerelease { get; }
    public ResolvedUpdateSource ResolvedSource { get; }
    public bool CanApplyInPlace => UpdateInfo is not null;

    public string VersionHeader => $"v{ShortVersion}";

    public int CompareTo(ISoftwareUpdate? other)
    {
        if (other is null) return 1;
        if (other is VelopackSoftwareUpdate velopackOther)
        {
            return _semanticVersion.CompareTo(velopackOther._semanticVersion);
        }

        return string.Compare(ShortVersion, other.ShortVersion, StringComparison.Ordinal);
    }
}
