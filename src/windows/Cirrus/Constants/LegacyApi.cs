namespace Cirrus.Constants;

/// <summary>
/// Marks code that session-backed pages replace, so what is left of it shows up as one warning list.
/// </summary>
/// <remarks>
/// Every <see cref="ObsoleteAttribute"/> on such code uses <see cref="DiagnosticId"/>: filter the build output on it
/// to see which pages still depend on the legacy path. Branches that cannot carry the attribute are tagged with
/// <see cref="CommentTag"/> instead, so a text search finds them.
/// </remarks>
internal static class LegacyApi
{
    /// <summary>
    /// Diagnostic ID reported where legacy code is still used.
    /// </summary>
    public const string DiagnosticId = "CIRRUS0001";

    /// <summary>
    /// Comment tag for legacy branches inside code that stays.
    /// </summary>
    public const string CommentTag = "LEGACY(session-migration)";
}
