using System.Text.Json;
using Cirrus.Generated.Attributes;
using Cirrus.Models.Network.Response;
using Cirrus.Network.EncryptionHandlers;
using Cirrus.Network.Exceptions;
using Cirrus.Network.Primitives;
using Cirrus.Network.Serialization;
using ManipulateTracksApiParameter = (ulong PlaylistId, System.Collections.Generic.List<ulong> TrackIds, bool IsToAdd);

namespace Cirrus.Network.Api;

partial class Playlist
{
    /// <summary>
    /// Adds/removes tracks to/from the specified playlist.
    /// API Route: /api/playlist/manipulate-tracks.
    /// </summary>
    [MusicApi("manipulate-tracks")]
    internal MusicApi<ManipulateTracksApiParameter, MusicApiResponse> ManipulateTracksApi => field ??= new(
        $"{RouteBase}/track/manipulate",
        HttpMethod.Post,
        new()
        {
            EncryptionHandler = WeapiHandler.Current
        },
        $"{Constants.RequestBase}/weapi/playlist/manipulate/tracks",
        p => new()
        {
            ["op"] = p.IsToAdd ? "add" : "del",
            ["pid"] = p.PlaylistId,
            ["trackIds"] = JsonSerializer.Serialize<List<ulong>>(p.TrackIds, NetworkSerializationContext.Default.ListUInt64),
            ["imme"] = "true"
        }
    );

    /// <summary>
    /// Outcome of adding tracks to or removing tracks from a playlist.
    /// </summary>
    public enum ManipulateTracksResult
    {
        /// <summary>
        /// The playlist was changed.
        /// </summary>
        Succeeded,
        /// <summary>
        /// The tracks to add are already in the playlist (status code 502).
        /// </summary>
        AlreadyInPlaylist,
        /// <summary>
        /// The server answered with another status code that it does not report as an error.
        /// </summary>
        Rejected
    }

    /// <summary>
    /// Adds tracks to the specified playlist.
    /// </summary>
    /// <param name="playlistId">ID of the playlist, which must be created by current user.</param>
    /// <param name="trackIds">IDs of the tracks.</param>
    /// <returns>Outcome of the operation.</returns>
    public Task<ManipulateTracksResult> AddTracksAsync(ulong playlistId, List<ulong> trackIds) =>
        ManipulateTracksAsync(playlistId, trackIds, true);

    /// <summary>
    /// Removes tracks from the specified playlist.
    /// </summary>
    /// <param name="playlistId">ID of the playlist, which must be created by current user.</param>
    /// <param name="trackIds">IDs of the tracks.</param>
    /// <returns>Outcome of the operation.</returns>
    public Task<ManipulateTracksResult> RemoveTracksAsync(ulong playlistId, List<ulong> trackIds) =>
        ManipulateTracksAsync(playlistId, trackIds, false);

    private async Task<ManipulateTracksResult> ManipulateTracksAsync(ulong playlistId, List<ulong> trackIds, bool isToAdd)
    {
        MusicApiResponse response;
        try
        {
            response = await ManipulateTracksApi.RequestAsync((playlistId, trackIds, isToAdd));
        }
        catch (UnsuccessfulResponseException ex) when (ex.StatusCode is 512)
        {
            // Reported by other clients: the server may reject a valid request with 512 and accept it
            // once the ID list is sent twice. Retried only once, so a real rejection costs one extra request.
            response = await ManipulateTracksApi.RequestAsync((playlistId, [.. trackIds, .. trackIds], isToAdd));
        }
        return response.StatusCode switch
        {
            200 => ManipulateTracksResult.Succeeded,
            502 => ManipulateTracksResult.AlreadyInPlaylist,
            _ => ManipulateTracksResult.Rejected
        };
    }
}