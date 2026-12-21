using System.Reflection;
using System.Runtime.InteropServices;
using Velopack.Locators;

namespace Cirrus.Utilities;

/// <summary>
/// Provides application metadata and local storage paths without requiring MSIX package identity.
/// </summary>
public static class AppEnvironment
{
    public const string ApplicationName = "Cirrus";

    public const string AppUserModelId = "BrandonWong.Cirrus";

    public const string GitHubRepoSlug = "brandonw3612/Cirrus";

    public const string GitHubRepoUrl = "https://github.com/brandonw3612/Cirrus";

    public static string VelopackChannel =>
        RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "win-arm64" : "win-x64";

    public static string ApplicationVersion { get; } = ResolveApplicationVersion();

    public static string InstalledDate { get; } = ResolveInstalledDate();

    public static string AppDirectory => AppContext.BaseDirectory;

    public static string LocalDataFolder => EnsureDirectory(
        Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ApplicationName));

    public static string LocalCacheFolder => EnsureDirectory(Path.Join(LocalDataFolder, "Cache"));

    public static string PreferencesFolder => EnsureDirectory(Path.Join(LocalDataFolder, "Preferences"));

    public static string ConfigFolder => EnsureDirectory(Path.Join(LocalDataFolder, "Config"));

    public static string WebView2UserDataFolder => EnsureDirectory(Path.Join(LocalCacheFolder, "WebView2"));

    public static string GetAssetPath(params string[] relativeSegments)
    {
        var path = AppDirectory;
        foreach (var segment in relativeSegments)
        {
            path = Path.Join(path, segment);
        }
        return path;
    }

    private static string EnsureDirectory(string path)
    {
        Directory.CreateDirectory(path);
        return path;
    }

    private static string ResolveApplicationVersion()
    {
        if (VelopackLocator.IsCurrentSet && VelopackLocator.Current.CurrentlyInstalledVersion is { } installedVersion)
        {
            return installedVersion.ToString();
        }

        var assembly = typeof(AppEnvironment).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            var plusIndex = informational.IndexOf('+');
            return plusIndex > 0 ? informational[..plusIndex] : informational;
        }

        var version = assembly.GetName().Version;
        return version is null ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    private static string ResolveInstalledDate()
    {
        var processPath = Environment.ProcessPath;
        var timestamp = !string.IsNullOrEmpty(processPath) && File.Exists(processPath)
            ? File.GetLastWriteTime(processPath)
            : DateTime.Now;
        return timestamp.ToString("yyyy-MM-dd");
    }
}
