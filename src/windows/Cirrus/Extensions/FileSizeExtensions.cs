using System.Globalization;

namespace Cirrus.Extensions;

/// <summary>
/// File size formatting.
/// </summary>
public static class FileSizeExtensions
{
    private static readonly string[] Units = ["KB", "MB", "GB", "TB"];

    /// <summary>
    /// A file size in decimal units (1 KB = 1000 bytes), such as <c>148.9 MB</c>,
    /// matching what the macOS app shows for the same size.
    /// </summary>
    public static string FormatFileSize(long bytes)
    {
        if (bytes < 1000)
        {
            return string.Create(CultureInfo.CurrentCulture, $"{Math.Max(0L, bytes)} B");
        }

        var value = bytes / 1000d;
        var unit = 0;
        while (value >= 1000d && unit < Units.Length - 1)
        {
            value /= 1000d;
            unit++;
        }

        // KB without decimals, MB with one, GB and up with two.
        var format = unit switch
        {
            0 => "0",
            1 => "0.#",
            _ => "0.##"
        };
        return $"{value.ToString(format, CultureInfo.CurrentCulture)} {Units[unit]}";
    }
}
