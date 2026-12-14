using Cirrus.Models.Abstract;
using Cirrus.Models.Shared.User;

namespace Cirrus.Application.Models;

/// <summary>
/// A user profile summary as shown in search results.
/// </summary>
/// <remarks>
/// Implements <see cref="IUser"/> so it can be navigated to and shared like <see cref="UserProfile"/>.
/// </remarks>
public sealed record UserReference(
    ulong UserId,
    string Nickname,
    string? AvatarImageUrl,
    string? Bio
) : IUser
{
    internal static UserReference FromUserProfile(UserProfile profile) => new(
        UserId: profile.UserId,
        Nickname: profile.Nickname,
        AvatarImageUrl: profile.AvatarImageUrl,
        Bio: string.IsNullOrWhiteSpace(profile.Bio) ? null : profile.Bio.Trim()
    );
}
