using Cirrus.Models.Shared.User;

namespace Cirrus.Application.Snapshots;

/// <summary>
/// Immutable snapshot representing the signed-in user and the capabilities granted by their membership.
/// </summary>
/// <param name="User">The signed-in user's profile, or <see langword="null"/> when signed out.</param>
/// <param name="MembershipType">The user's effective membership tier.</param>
/// <param name="CanPlayPremiumTracks">Whether the user can play tracks that require a membership.</param>
/// <param name="CanUseLosslessAudio">Whether the user can select lossless, Hi-Res and spatial audio qualities.</param>
/// <param name="CanUseMasterAudio">Whether the user can select master and surround audio qualities.</param>
/// <param name="IsLoading">Whether the login status or membership is being refreshed.</param>
public sealed record AccountSnapshot(
    UserProfile? User,
    MembershipType MembershipType,
    bool CanPlayPremiumTracks,
    bool CanUseLosslessAudio,
    bool CanUseMasterAudio,
    bool IsLoading
)
{
    internal static AccountSnapshot Create(UserProfile? user, MembershipType membershipType, bool isLoading)
    {
        // A signed-out session never carries membership capabilities.
        if (user is null)
        {
            membershipType = MembershipType.None;
        }
        return new AccountSnapshot(
            User: user,
            MembershipType: membershipType,
            CanPlayPremiumTracks: membershipType.HasAccessToPremiumTracks(),
            CanUseLosslessAudio: membershipType.HasAccessToLosslessAudio(),
            CanUseMasterAudio: membershipType.HasAccessToMasterAudio(),
            IsLoading: isLoading
        );
    }
}
