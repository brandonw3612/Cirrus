namespace Cirrus.Application.Exceptions;

/// <summary>
/// Kind of content a page session displays.
/// </summary>
public enum PageContentKind
{
    Album,
    Artist,
    Playlist,
    User
}

/// <summary>
/// Exception thrown when a page session's target content does not exist on the server.
/// UI layers can match on <see cref="ContentKind"/> to show a localized message;
/// <see cref="Exception.Message"/> is an English fallback.
/// </summary>
public sealed class PageContentNotFoundException : Exception
{
    /// <summary>
    /// Constructs a new <see cref="PageContentNotFoundException"/>.
    /// </summary>
    /// <param name="contentKind">Kind of the missing content.</param>
    /// <param name="contentId">ID of the missing content.</param>
    public PageContentNotFoundException(PageContentKind contentKind, ulong contentId)
        : base(GetDefaultMessage(contentKind))
    {
        ContentKind = contentKind;
        ContentId = contentId;
    }

    /// <summary>
    /// Kind of the missing content.
    /// </summary>
    public PageContentKind ContentKind { get; }

    /// <summary>
    /// ID of the missing content.
    /// </summary>
    public ulong ContentId { get; }

    private static string GetDefaultMessage(PageContentKind contentKind) => contentKind switch
    {
        PageContentKind.Album => "Album could not be found.",
        PageContentKind.Artist => "Artist could not be found.",
        PageContentKind.Playlist => "Playlist could not be found.",
        PageContentKind.User => "User profile could not be found.",
        _ => "Content could not be found."
    };
}
