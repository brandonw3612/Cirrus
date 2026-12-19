using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Business.Lyrics;
using Cirrus.Models.Business.Playback;
using Cirrus.Models.Business.Playlist;
using Cirrus.Models.Business.Track;
using Cirrus.Models.Serialization;
using Cirrus.Models.Shared.User;
using Microsoft.Data.Sqlite;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cirrus.Models.Business.Album;

namespace Cirrus.Data;

public class SqliteCacheService : ICacheService
{
    private readonly string _conStr;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    
    public SqliteCacheService(string cacheDirectory)
    {
        Directory.CreateDirectory(cacheDirectory);
        var dbPath = Path.Combine(cacheDirectory, "cache.db");

        _conStr = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            Pooling = true
        }.ToString();
    }
    
    public async ValueTask InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_conStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = BuildMetaCommand();
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string BuildMetaCommand()
    {
        StringBuilder sb = new();
        sb.AppendLine(SQL.Meta.GlobalConfig);
        sb.AppendLine(SQL.Meta.TracksCache);
        sb.AppendLine(SQL.Meta.LyricsCache);
        sb.AppendLine(SQL.Meta.PlaylistsCache);
        sb.AppendLine(SQL.Meta.AlbumsCache);
        sb.AppendLine(SQL.Meta.PersonalCache);
        return sb.ToString();
    }
    
    public async Task<Dictionary<ulong, OnlineTrack>> GetOnlineTracksAsync(IReadOnlyList<ulong> trackIds, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<ulong, OnlineTrack>(trackIds.Count);
        if (trackIds.Count == 0) return result;
        
        await using var connection = new SqliteConnection(_conStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = SQL.Track.Get;
        var idsJson = JsonSerializer.Serialize(trackIds.ToArray(), NativeModelSerializationContext.Default.UInt64Array);
        var minValidTime = DateTimeOffset.UtcNow.Subtract(TTL.Track).ToUnixTimeSeconds();
        cmd.Parameters.AddWithValue("$idsJson", idsJson);
        cmd.Parameters.AddWithValue("$minTime", minValidTime);
        cmd.Parameters.AddWithValue("$version", Version.TrackCache);
        
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var id = unchecked((ulong)reader.GetInt64(0));
            var payloadBytes = (byte[])reader["Payload"];
            var track = JsonSerializer.Deserialize(payloadBytes, NativeModelSerializationContext.Default.OnlineTrack);
            if (track is not null) result[id] = track;
        }
        return result;
    }
    
    public async Task SaveOnlineTracksAsync(IReadOnlyList<OnlineTrack> tracks, CancellationToken cancellationToken = default)
    {
        if (tracks.Count == 0) return;

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using var cmd = connection.CreateCommand();
            cmd.Transaction = (SqliteTransaction)transaction;
            cmd.CommandText = SQL.Track.Upsert;
            var pId = cmd.Parameters.Add("$id", SqliteType.Integer);
            var pPayload = cmd.Parameters.Add("$payload", SqliteType.Blob);
            var pUpdatedAt = cmd.Parameters.Add("$updatedAt", SqliteType.Integer);
            var pVersion = cmd.Parameters.Add("$version", SqliteType.Integer);
            
            foreach (var track in tracks)
            {
                pId.Value = unchecked((long)track.TrackId);
                pPayload.Value = JsonSerializer.SerializeToUtf8Bytes(track, NativeModelSerializationContext.Default.OnlineTrack);
                pUpdatedAt.Value = now;
                pVersion.Value = Version.TrackCache;
                
                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<TrackLyrics?> GetLyricsAsync(ulong trackId, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_conStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = SQL.Lyrics.Get;
        cmd.Parameters.AddWithValue("$id", unchecked((long)trackId));
        var minValidTime = DateTimeOffset.UtcNow.Subtract(TTL.Lyrics).ToUnixTimeSeconds();
        cmd.Parameters.AddWithValue("$minTime", minValidTime);
        cmd.Parameters.AddWithValue("$version", Version.LyricsCache);
        
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
        var payloadBytes = (byte[])reader["Payload"];
        return JsonSerializer.Deserialize(payloadBytes, NativeModelSerializationContext.Default.TrackLyrics);
    }

    public async Task SaveLyricsAsync(ulong trackId, TrackLyrics lyrics, CancellationToken cancellationToken = default)
    {
        var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(lyrics, NativeModelSerializationContext.Default.TrackLyrics);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = connection.CreateCommand();
            cmd.CommandText = SQL.Lyrics.Upsert;
            cmd.Parameters.AddWithValue("$id", unchecked((long)trackId));
            cmd.Parameters.AddWithValue("$payload", payloadBytes);
            cmd.Parameters.AddWithValue("$updatedAt", now);
            cmd.Parameters.AddWithValue("$version", Version.LyricsCache);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<Dictionary<ulong, OnlinePlaylist>> GetPlaylistsAsync(IReadOnlyList<ulong> playlistIds, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<ulong, OnlinePlaylist>(playlistIds.Count);
        if (playlistIds.Count == 0) return result;
        
        await using var connection = new SqliteConnection(_conStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = SQL.Playlist.Get;
        var idsJson = JsonSerializer.Serialize(playlistIds.ToArray(), NativeModelSerializationContext.Default.UInt64Array);
        var minValidTime = DateTimeOffset.UtcNow.Subtract(TTL.Playlist).ToUnixTimeSeconds();
        cmd.Parameters.AddWithValue("$idsJson", idsJson);
        cmd.Parameters.AddWithValue("$minTime", minValidTime);
        cmd.Parameters.AddWithValue("$version", Version.PlaylistCache);
        
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var id = unchecked((ulong)reader.GetInt64(0));
            var payloadBytes = (byte[])reader["Payload"];
            var playlist = JsonSerializer.Deserialize(payloadBytes, NativeModelSerializationContext.Default.OnlinePlaylist);
            if (playlist is not null) result[id] = playlist;
        }
        return result;
    }

    public async Task SavePlaylistsAsync(IReadOnlyList<OnlinePlaylist> playlists, CancellationToken cancellationToken = default)
    {
        if (playlists.Count == 0) return;

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            
            await using var cmd = connection.CreateCommand();
            cmd.Transaction = (SqliteTransaction)transaction;
            cmd.CommandText = SQL.Playlist.Upsert;
            var pId = cmd.Parameters.Add("$id", SqliteType.Integer);
            var pPayload = cmd.Parameters.Add("$payload", SqliteType.Blob);
            var pUpdatedAt = cmd.Parameters.Add("$updatedAt", SqliteType.Integer);
            var pVersion = cmd.Parameters.Add("$version", SqliteType.Integer);
            
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            
            foreach (var playlist in playlists)
            {
                pId.Value = unchecked((long)playlist.PlaylistId);
                pPayload.Value = JsonSerializer.SerializeToUtf8Bytes(playlist, NativeModelSerializationContext.Default.OnlinePlaylist);
                pUpdatedAt.Value = now;
                pVersion.Value = Version.PlaylistCache;
                
                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task RemovePlaylistsAsync(IReadOnlyList<ulong> playlistIds, CancellationToken cancellationToken = default)
    {
        if (playlistIds.Count == 0) return;

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = connection.CreateCommand();
            cmd.CommandText = SQL.Playlist.Delete;
            var idsJson = JsonSerializer.Serialize(playlistIds.ToArray(), NativeModelSerializationContext.Default.UInt64Array);
            cmd.Parameters.AddWithValue("$idsJson", idsJson);

            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<Dictionary<ulong, OnlineAlbum>> GetAlbumsAsync(IReadOnlyList<ulong> albumIds, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<ulong, OnlineAlbum>(albumIds.Count);
        if (albumIds.Count == 0) return result;
        
        await using var connection = new SqliteConnection(_conStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = SQL.Album.Get;
        var idsJson = JsonSerializer.Serialize(albumIds.ToArray(), NativeModelSerializationContext.Default.UInt64Array);
        var minValidTime = DateTimeOffset.UtcNow.Subtract(TTL.Album).ToUnixTimeSeconds();
        cmd.Parameters.AddWithValue("$idsJson", idsJson);
        cmd.Parameters.AddWithValue("$minTime", minValidTime);
        cmd.Parameters.AddWithValue("$version", Version.AlbumCache);
        
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var id = unchecked((ulong)reader.GetInt64(0));
            var payloadBytes = (byte[])reader["Payload"];
            var album = JsonSerializer.Deserialize(payloadBytes, NativeModelSerializationContext.Default.OnlineAlbum);
            if (album is not null) result[id] = album;
        }
        return result;
    }

    public async Task SaveAlbumsAsync(IReadOnlyList<OnlineAlbum> albums, CancellationToken cancellationToken = default)
    {
        if (albums.Count == 0) return;

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            
            await using var cmd = connection.CreateCommand();
            cmd.Transaction = (SqliteTransaction)transaction;
            cmd.CommandText = SQL.Album.Upsert;
            var pId = cmd.Parameters.Add("$id", SqliteType.Integer);
            var pPayload = cmd.Parameters.Add("$payload", SqliteType.Blob);
            var pUpdatedAt = cmd.Parameters.Add("$updatedAt", SqliteType.Integer);
            var pVersion = cmd.Parameters.Add("$version", SqliteType.Integer);
            
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            
            foreach (var album in albums)
            {
                pId.Value = unchecked((long)album.AlbumId);
                pPayload.Value = JsonSerializer.SerializeToUtf8Bytes(album, NativeModelSerializationContext.Default.OnlineAlbum);
                pUpdatedAt.Value = now;
                pVersion.Value = Version.AlbumCache;
                
                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private const string UserProfileKey = "Profile";
    
    public async Task<UserProfile?> GetPersonalProfileAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_conStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = SQL.Personal.Get;
        cmd.Parameters.AddWithValue("$id", UserProfileKey);
        var minValidTime = DateTimeOffset.UtcNow.Subtract(TTL.Personal.Profile).ToUnixTimeSeconds();
        cmd.Parameters.AddWithValue("$minTime", minValidTime);
        cmd.Parameters.AddWithValue("$version", Version.Personal.ProfileCache);
        
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
        var payloadBytes = (byte[])reader["Payload"];
        return JsonSerializer.Deserialize(payloadBytes, NativeModelSerializationContext.Default.UserProfile);
    }

    public async Task SavePersonalProfileAsync(UserProfile profile, CancellationToken cancellationToken = default)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = SQL.Personal.Upsert;
            cmd.Parameters.AddWithValue("$id", UserProfileKey);
            cmd.Parameters.AddWithValue("$payload", JsonSerializer.SerializeToUtf8Bytes(profile, NativeModelSerializationContext.Default.UserProfile));
            cmd.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            cmd.Parameters.AddWithValue("$version", Version.Personal.ProfileCache);
            
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private const string PersonalMembershipKey = "Membership";

    public async Task<MembershipType?> GetPersonalMembershipAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_conStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = SQL.Personal.Get;
        cmd.Parameters.AddWithValue("$id", PersonalMembershipKey);
        var minValidTime = DateTimeOffset.UtcNow.Subtract(TTL.Personal.Membership).ToUnixTimeSeconds();
        cmd.Parameters.AddWithValue("$minTime", minValidTime);
        cmd.Parameters.AddWithValue("$version", Version.Personal.MembershipCache);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
        var payloadBytes = (byte[])reader["Payload"];
        var rawValue = JsonSerializer.Deserialize(payloadBytes, NativeModelSerializationContext.Default.Int32);
        return (MembershipType)rawValue;
    }

    public async Task SavePersonalMembershipAsync(MembershipType membershipType, CancellationToken cancellationToken = default)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = connection.CreateCommand();
            cmd.CommandText = SQL.Personal.Upsert;
            cmd.Parameters.AddWithValue("$id", PersonalMembershipKey);
            cmd.Parameters.AddWithValue("$payload", JsonSerializer.SerializeToUtf8Bytes((int)membershipType, NativeModelSerializationContext.Default.Int32));
            cmd.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            cmd.Parameters.AddWithValue("$version", Version.Personal.MembershipCache);

            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task ClearPersonalAccountAsync(CancellationToken cancellationToken = default)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            await using var profileCmd = connection.CreateCommand();
            profileCmd.Transaction = (SqliteTransaction)transaction;
            profileCmd.CommandText = SQL.Personal.Delete;
            profileCmd.Parameters.AddWithValue("$id", UserProfileKey);
            await profileCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            await using var membershipCmd = connection.CreateCommand();
            membershipCmd.Transaction = (SqliteTransaction)transaction;
            membershipCmd.CommandText = SQL.Personal.Delete;
            membershipCmd.Parameters.AddWithValue("$id", PersonalMembershipKey);
            await membershipCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            await using var albumsCmd = connection.CreateCommand();
            albumsCmd.Transaction = (SqliteTransaction)transaction;
            albumsCmd.CommandText = SQL.Personal.Delete;
            albumsCmd.Parameters.AddWithValue("$id", PersonalAlbumKey);
            await albumsCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            await using var cloudTracksCmd = connection.CreateCommand();
            cloudTracksCmd.Transaction = (SqliteTransaction)transaction;
            cloudTracksCmd.CommandText = SQL.Personal.Delete;
            cloudTracksCmd.Parameters.AddWithValue("$id", PersonalCloudTrackKey);
            await cloudTracksCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            // Recommendations belong to the account, so the next account must not see them.
            foreach (var key in (string[])[DailyMixKey, DailyPlaylistsKey, NewReleasesKey])
            {
                await using var recommendationCmd = connection.CreateCommand();
                recommendationCmd.Transaction = (SqliteTransaction)transaction;
                recommendationCmd.CommandText = SQL.Personal.Delete;
                recommendationCmd.Parameters.AddWithValue("$id", key);
                await recommendationCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private const string PersonalPlaylistKey = "Playlists";
    
    public async IAsyncEnumerable<OnlinePlaylist> GetPersonalPlaylistsAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_conStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        var now = DateTimeOffset.UtcNow;
        
        await using var idCmd = connection.CreateCommand();
        idCmd.CommandText = SQL.Personal.Get;
        idCmd.Parameters.AddWithValue("$id", PersonalPlaylistKey);
        var idMvt = now.Subtract(TTL.Personal.Playlists).ToUnixTimeSeconds();
        idCmd.Parameters.AddWithValue("$minTime", idMvt);
        idCmd.Parameters.AddWithValue("$version", Version.Personal.PlaylistsCache);
        
        await using var idReader = await idCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await idReader.ReadAsync(cancellationToken).ConfigureAwait(false)) yield break;
        var payloadBytes = (byte[])idReader["Payload"];
        var ids = JsonSerializer.Deserialize(payloadBytes, NativeModelSerializationContext.Default.UInt64Array);
        if (ids is null || ids.Length == 0) yield break;
        
        await using var plCmd = connection.CreateCommand();
        plCmd.CommandText = SQL.Playlist.GetBrief;
        var idsJson = JsonSerializer.Serialize(ids, NativeModelSerializationContext.Default.UInt64Array);
        plCmd.Parameters.AddWithValue("$idsJson", idsJson);
        var plMvt = now.Subtract(TTL.Playlist).ToUnixTimeSeconds();
        plCmd.Parameters.AddWithValue("$minTime", plMvt);
        plCmd.Parameters.AddWithValue("$version", Version.PlaylistCache);
        
        var map = new Dictionary<ulong, OnlinePlaylist>(ids.Length);
        await using var plReader = await plCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await plReader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var id = unchecked((ulong)plReader.GetInt64(0));
            var plPayloadBytes = (byte[])plReader["Payload"];
            var playlist = JsonSerializer.Deserialize(plPayloadBytes, NativeModelSerializationContext.Default.OnlinePlaylist);
            if (playlist is not null) map[id] = playlist;
        }
        
        foreach (var id in ids)
        {
            if (map.TryGetValue(id, out var playlist)) yield return playlist;
            else yield break;
        }
    }

    public async Task SavePersonalPlaylistsAsync(IReadOnlyList<OnlinePlaylist> playlists, CancellationToken cancellationToken = default)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using var idCmd = connection.CreateCommand();
            idCmd.Transaction = (SqliteTransaction)transaction;
            idCmd.CommandText = SQL.Personal.Upsert;

            idCmd.Parameters.AddWithValue("$id", PersonalPlaylistKey);
            var ids = playlists.Select(p => p.PlaylistId).ToArray();
            var idsJson = JsonSerializer.SerializeToUtf8Bytes(ids, NativeModelSerializationContext.Default.UInt64Array);
            idCmd.Parameters.AddWithValue("$payload", idsJson);
            idCmd.Parameters.AddWithValue("$updatedAt", now);
            idCmd.Parameters.AddWithValue("$version", Version.Personal.PlaylistsCache);
            
            await idCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            
            var plCmd = connection.CreateCommand();
            plCmd.Transaction = (SqliteTransaction)transaction;
            plCmd.CommandText = SQL.Playlist.UpsertBrief;
            var pId = plCmd.Parameters.Add("$id", SqliteType.Integer);
            var pPayload = plCmd.Parameters.Add("$payload", SqliteType.Blob);
            var pUpdatedAt = plCmd.Parameters.Add("$updatedAt", SqliteType.Integer);
            var pVersion = plCmd.Parameters.Add("$version", SqliteType.Integer);
            
            foreach (var playlist in playlists)
            {
                pId.Value = unchecked((long)playlist.PlaylistId);
                pPayload.Value = JsonSerializer.SerializeToUtf8Bytes(playlist, NativeModelSerializationContext.Default.OnlinePlaylist);
                pUpdatedAt.Value = now;
                pVersion.Value = Version.PlaylistCache;

                await plCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private const string PersonalAlbumKey = "Albums";
    
    public async Task<PersonalAlbumList?> GetPersonalAlbumsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_conStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        var now = DateTimeOffset.UtcNow;

        PersonalAlbumListIndex? index;
        long updatedAt;
        await using (var idCmd = connection.CreateCommand())
        {
            idCmd.CommandText = SQL.Personal.Get;
            idCmd.Parameters.AddWithValue("$id", PersonalAlbumKey);
            var idMvt = now.Subtract(TTL.Personal.Albums).ToUnixTimeSeconds();
            idCmd.Parameters.AddWithValue("$minTime", idMvt);
            idCmd.Parameters.AddWithValue("$version", Version.Personal.AlbumsCache);

            await using var idReader = await idCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await idReader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
            var payloadBytes = (byte[])idReader["Payload"];
            index = JsonSerializer.Deserialize(payloadBytes, NativeModelSerializationContext.Default.PersonalAlbumListIndex);
            updatedAt = idReader.GetInt64(idReader.GetOrdinal("UpdatedAt"));
        }

        if (index is null) return null;

        var updatedTime = DateTimeOffset.FromUnixTimeSeconds(updatedAt);
        var ids = index.AlbumIds;
        if (ids.Length == 0) return new PersonalAlbumList([], index.FullAlbumCount, updatedTime);

        await using var alCmd = connection.CreateCommand();
        alCmd.CommandText = SQL.Album.GetBrief;
        var idsJson = JsonSerializer.Serialize(ids, NativeModelSerializationContext.Default.UInt64Array);
        alCmd.Parameters.AddWithValue("$idsJson", idsJson);
        var alMvt = now.Subtract(TTL.Album).ToUnixTimeSeconds();
        alCmd.Parameters.AddWithValue("$minTime", alMvt);
        alCmd.Parameters.AddWithValue("$version", Version.AlbumCache);

        var map = new Dictionary<ulong, OnlineAlbumBrief>(ids.Length);
        await using var alReader = await alCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await alReader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var id = unchecked((ulong)alReader.GetInt64(0));
            var alPayloadBytes = (byte[])alReader["Payload"];
            var album = JsonSerializer.Deserialize(alPayloadBytes, NativeModelSerializationContext.Default.OnlineAlbumBrief);
            if (album is not null) map[id] = album;
        }

        // A list with a hole is not the complete list: report no cache rather than a silently shortened one.
        var albums = new OnlineAlbumBrief[ids.Length];
        for (var i = 0; i < ids.Length; i++)
        {
            if (!map.TryGetValue(ids[i], out var album)) return null;
            albums[i] = album;
        }
        return new PersonalAlbumList(albums, index.FullAlbumCount, updatedTime);
    }

    public async Task SavePersonalAlbumsAsync(
        IReadOnlyList<OnlineAlbumBrief> albums,
        int fullAlbumCount,
        CancellationToken cancellationToken = default
    )
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using var idCmd = connection.CreateCommand();
            idCmd.Transaction = (SqliteTransaction)transaction;
            idCmd.CommandText = SQL.Personal.Upsert;

            var index = new PersonalAlbumListIndex
            {
                AlbumIds = albums.Select(a => a.AlbumId).Distinct().ToArray(),
                FullAlbumCount = fullAlbumCount
            };
            idCmd.Parameters.AddWithValue("$id", PersonalAlbumKey);
            var indexJson = JsonSerializer.SerializeToUtf8Bytes(index, NativeModelSerializationContext.Default.PersonalAlbumListIndex);
            idCmd.Parameters.AddWithValue("$payload", indexJson);
            idCmd.Parameters.AddWithValue("$updatedAt", now);
            idCmd.Parameters.AddWithValue("$version", Version.Personal.AlbumsCache);
            
            await idCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            
            await using var alCmd = connection.CreateCommand();
            alCmd.Transaction = (SqliteTransaction)transaction;
            alCmd.CommandText = SQL.Album.UpsertBrief;
            var aId = alCmd.Parameters.Add("$id", SqliteType.Integer);
            var aPayload = alCmd.Parameters.Add("$payload", SqliteType.Blob);
            var aUpdatedAt = alCmd.Parameters.Add("$updatedAt", SqliteType.Integer);
            var aVersion = alCmd.Parameters.Add("$version", SqliteType.Integer);
            
            foreach (var album in albums)
            {
                aId.Value = unchecked((long)album.AlbumId);
                aPayload.Value = JsonSerializer.SerializeToUtf8Bytes(album, NativeModelSerializationContext.Default.OnlineAlbumBrief);
                aUpdatedAt.Value = now;
                aVersion.Value = Version.AlbumCache;

                await alCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private const string PersonalCloudTrackKey = "CloudTracks";

    public async Task<PersonalCloudTrackList?> GetPersonalCloudTracksAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_conStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        var now = DateTimeOffset.UtcNow;

        PersonalCloudTrackListIndex? index;
        long updatedAt;
        await using (var idCmd = connection.CreateCommand())
        {
            idCmd.CommandText = SQL.Personal.Get;
            idCmd.Parameters.AddWithValue("$id", PersonalCloudTrackKey);
            var idMvt = now.Subtract(TTL.Personal.CloudTracks).ToUnixTimeSeconds();
            idCmd.Parameters.AddWithValue("$minTime", idMvt);
            idCmd.Parameters.AddWithValue("$version", Version.Personal.CloudTracksCache);

            await using var idReader = await idCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await idReader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
            var payloadBytes = (byte[])idReader["Payload"];
            index = JsonSerializer.Deserialize(payloadBytes, NativeModelSerializationContext.Default.PersonalCloudTrackListIndex);
            updatedAt = idReader.GetInt64(idReader.GetOrdinal("UpdatedAt"));
        }

        if (index is null) return null;

        var updatedTime = DateTimeOffset.FromUnixTimeSeconds(updatedAt);
        var infos = index.Tracks;
        if (infos.Length == 0) return new PersonalCloudTrackList([], index.FullTrackCount, updatedTime);

        await using var trCmd = connection.CreateCommand();
        trCmd.CommandText = SQL.Track.Get;
        var ids = infos.Select(static i => i.TrackId).ToArray();
        var idsJson = JsonSerializer.Serialize(ids, NativeModelSerializationContext.Default.UInt64Array);
        trCmd.Parameters.AddWithValue("$idsJson", idsJson);
        var trMvt = now.Subtract(TTL.Track).ToUnixTimeSeconds();
        trCmd.Parameters.AddWithValue("$minTime", trMvt);
        trCmd.Parameters.AddWithValue("$version", Version.TrackCache);

        var map = new Dictionary<ulong, OnlineTrack>(ids.Length);
        await using var trReader = await trCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await trReader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var id = unchecked((ulong)trReader.GetInt64(0));
            var trPayloadBytes = (byte[])trReader["Payload"];
            var track = JsonSerializer.Deserialize(trPayloadBytes, NativeModelSerializationContext.Default.OnlineTrack);
            if (track is not null) map[id] = track;
        }

        // A list with a hole is not the complete list: report no cache rather than a silently shortened one.
        var tracks = new PersonalCloudTrack[infos.Length];
        for (var i = 0; i < infos.Length; i++)
        {
            if (!map.TryGetValue(infos[i].TrackId, out var track)) return null;
            tracks[i] = new PersonalCloudTrack(track, infos[i]);
        }
        return new PersonalCloudTrackList(tracks, index.FullTrackCount, updatedTime);
    }

    public async Task SavePersonalCloudTracksAsync(
        IReadOnlyList<PersonalCloudTrack> tracks,
        int fullTrackCount,
        CancellationToken cancellationToken = default
    )
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using var idCmd = connection.CreateCommand();
            idCmd.Transaction = (SqliteTransaction)transaction;
            idCmd.CommandText = SQL.Personal.Upsert;

            var index = new PersonalCloudTrackListIndex
            {
                Tracks = tracks
                    .Select(static t => t.Info)
                    .DistinctBy(static i => i.TrackId)
                    .ToArray(),
                FullTrackCount = fullTrackCount
            };
            idCmd.Parameters.AddWithValue("$id", PersonalCloudTrackKey);
            var indexJson = JsonSerializer.SerializeToUtf8Bytes(index, NativeModelSerializationContext.Default.PersonalCloudTrackListIndex);
            idCmd.Parameters.AddWithValue("$payload", indexJson);
            idCmd.Parameters.AddWithValue("$updatedAt", now);
            idCmd.Parameters.AddWithValue("$version", Version.Personal.CloudTracksCache);

            await idCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            await using var trCmd = connection.CreateCommand();
            trCmd.Transaction = (SqliteTransaction)transaction;
            trCmd.CommandText = SQL.Track.Upsert;
            var tId = trCmd.Parameters.Add("$id", SqliteType.Integer);
            var tPayload = trCmd.Parameters.Add("$payload", SqliteType.Blob);
            var tUpdatedAt = trCmd.Parameters.Add("$updatedAt", SqliteType.Integer);
            var tVersion = trCmd.Parameters.Add("$version", SqliteType.Integer);

            foreach (var entry in tracks)
            {
                tId.Value = unchecked((long)entry.Track.TrackId);
                tPayload.Value = JsonSerializer.SerializeToUtf8Bytes(entry.Track, NativeModelSerializationContext.Default.OnlineTrack);
                tUpdatedAt.Value = now;
                tVersion.Value = Version.TrackCache;

                await trCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private const string PlaybackQueueKey = "PlaybackQueue";
    private const string PlaybackQueueIndexKey = "PlaybackQueueIndex";
    private const string PlaybackQueueSourceKey = "PlaybackQueueSource";
    
    public async Task<(IAudioTrack<ulong>[] Queue, int Index, PlaybackSource? Source)?> GetPlaybackQueueAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_conStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        
        await using var idCmd = connection.CreateCommand();
        idCmd.CommandText = SQL.Personal.Get;
        idCmd.Parameters.AddWithValue("$id", PlaybackQueueKey);
        idCmd.Parameters.AddWithValue("$minTime", 0);
        idCmd.Parameters.AddWithValue("$version", 1);
        
        await using var idReader = await idCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await idReader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
        var payloadBytes = (byte[])idReader["Payload"];
        var ids = JsonSerializer.Deserialize(payloadBytes, NativeModelSerializationContext.Default.UInt64Array);
        if (ids is null || ids.Length == 0) return null;
        
        await using var qCmd = connection.CreateCommand();
        qCmd.CommandText = SQL.Track.Get;
        var idsJson = JsonSerializer.Serialize(ids, NativeModelSerializationContext.Default.UInt64Array);
        qCmd.Parameters.AddWithValue("$idsJson", idsJson);
        var minValidTime = DateTimeOffset.UtcNow.Subtract(TTL.Track).ToUnixTimeSeconds();
        qCmd.Parameters.AddWithValue("$minTime", minValidTime);
        qCmd.Parameters.AddWithValue("$version", Version.TrackCache);
        
        var map = new Dictionary<ulong, IAudioTrack<ulong>>(ids.Length);
        await using var qReader = await qCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await qReader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var id = unchecked((ulong)qReader.GetInt64(0));
            var tPayload = (byte[])qReader["Payload"];
            var track = JsonSerializer.Deserialize(tPayload, NativeModelSerializationContext.Default.OnlineTrack);
            if (track is not null) map[id] = track;
        }

        List<IAudioTrack<ulong>> queue = new();
        foreach (var id in ids)
        {
            if (map.TryGetValue(id, out var track)) queue.Add(track);
            else return null;
        }
        
        await using var indexCmd = connection.CreateCommand();
        indexCmd.CommandText = SQL.Personal.Get;
        indexCmd.Parameters.AddWithValue("$id", PlaybackQueueIndexKey);
        indexCmd.Parameters.AddWithValue("$minTime", 0);
        indexCmd.Parameters.AddWithValue("$version", 1);
        
        await using var indexReader = await indexCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await indexReader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
        var indexPayload = (byte[])indexReader["Payload"];
        var index = JsonSerializer.Deserialize(indexPayload, NativeModelSerializationContext.Default.Int32);
        if (index < 0 || index >= queue.Count) return null;

        PlaybackSource? source = null;
        await using var sourceCmd = connection.CreateCommand();
        sourceCmd.CommandText = SQL.Personal.Get;
        sourceCmd.Parameters.AddWithValue("$id", PlaybackQueueSourceKey);
        sourceCmd.Parameters.AddWithValue("$minTime", 0);
        sourceCmd.Parameters.AddWithValue("$version", 1);

        await using var sourceReader = await sourceCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (await sourceReader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            try
            {
                var sourcePayload = (byte[])sourceReader["Payload"];
                source = JsonSerializer.Deserialize(sourcePayload, NativeModelSerializationContext.Default.PlaybackSource);
            }
            catch (JsonException)
            {
                source = null;
            }
        }
        
        return (queue.ToArray(), index, source);
    }

    public async Task SavePlaybackQueueAsync(
        IReadOnlyList<IAudioTrack<ulong>> queue,
        PlaybackSource? source = null,
        CancellationToken cancellationToken = default)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            
            var queueCmd = connection.CreateCommand();
            queueCmd.Transaction = (SqliteTransaction)transaction;
            queueCmd.CommandText = SQL.Personal.Upsert;
            queueCmd.Parameters.AddWithValue("$id", PlaybackQueueKey);
            var ids = queue.Select(t => t.TrackId).ToArray();
            var idsJson = JsonSerializer.SerializeToUtf8Bytes(ids, NativeModelSerializationContext.Default.UInt64Array);
            queueCmd.Parameters.AddWithValue("$payload", idsJson);
            queueCmd.Parameters.AddWithValue("$updatedAt", now);
            queueCmd.Parameters.AddWithValue("$version", 1);
            await queueCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            var sourceCmd = connection.CreateCommand();
            sourceCmd.Transaction = (SqliteTransaction)transaction;
            if (source is not null)
            {
                sourceCmd.CommandText = SQL.Personal.Upsert;
                sourceCmd.Parameters.AddWithValue("$id", PlaybackQueueSourceKey);
                var sourceJson = JsonSerializer.SerializeToUtf8Bytes(source, NativeModelSerializationContext.Default.PlaybackSource);
                sourceCmd.Parameters.AddWithValue("$payload", sourceJson);
                sourceCmd.Parameters.AddWithValue("$updatedAt", now);
                sourceCmd.Parameters.AddWithValue("$version", 1);
            }
            else
            {
                sourceCmd.CommandText = SQL.Personal.Delete;
                sourceCmd.Parameters.AddWithValue("$id", PlaybackQueueSourceKey);
            }
            await sourceCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            
            var trackCmd = connection.CreateCommand();
            trackCmd.Transaction = (SqliteTransaction)transaction;
            trackCmd.CommandText = SQL.Track.Upsert;
            
            var pId = trackCmd.Parameters.Add("$id", SqliteType.Integer);
            var pPayload = trackCmd.Parameters.Add("$payload", SqliteType.Blob);
            var pUpdatedAt = trackCmd.Parameters.Add("$updatedAt", SqliteType.Integer);
            var pVersion = trackCmd.Parameters.Add("$version", SqliteType.Integer);

            foreach (var track in queue)
            {
                if (track is not OnlineTrack ot) return;
                pId.Value = unchecked((long)ot.TrackId);
                pPayload.Value = JsonSerializer.SerializeToUtf8Bytes(ot, NativeModelSerializationContext.Default.OnlineTrack);
                pUpdatedAt.Value = now;
                pVersion.Value = Version.TrackCache;
                
                await trackCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task SavePlaybackQueueIndexAsync(int index, CancellationToken cancellationToken = default)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = connection.CreateCommand();
            cmd.CommandText = SQL.Personal.Upsert;
            cmd.Parameters.AddWithValue("$id", PlaybackQueueIndexKey);
            var indexJson = JsonSerializer.SerializeToUtf8Bytes(index, NativeModelSerializationContext.Default.Int32);
            cmd.Parameters.AddWithValue("$payload", indexJson);
            cmd.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            cmd.Parameters.AddWithValue("$version", 1);
            
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task ClearPlaybackQueueAsync(CancellationToken cancellationToken = default)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            
            var queueCmd = connection.CreateCommand();
            queueCmd.Transaction = (SqliteTransaction)transaction;
            queueCmd.CommandText = SQL.Personal.Delete;
            queueCmd.Parameters.AddWithValue("$id", PlaybackQueueKey);
            await queueCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            
            var indexCmd = connection.CreateCommand();
            indexCmd.Transaction = (SqliteTransaction)transaction;
            indexCmd.CommandText = SQL.Personal.Delete;
            indexCmd.Parameters.AddWithValue("$id", PlaybackQueueIndexKey);
            await indexCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            var sourceCmd = connection.CreateCommand();
            sourceCmd.Transaction = (SqliteTransaction)transaction;
            sourceCmd.CommandText = SQL.Personal.Delete;
            sourceCmd.Parameters.AddWithValue("$id", PlaybackQueueSourceKey);
            await sourceCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private const string DailyMixKey = "DailyMix";

    /// <summary>
    /// Returns when the daily recommendations last refreshed: NetEase refreshes them at 06:00 in China Standard Time.
    /// Entries cached before it are outdated.
    /// </summary>
    private static DateTimeOffset GetDailyRecommendationRefreshTime(DateTimeOffset now)
    {
        var chinaStandardTime = TimeSpan.FromHours(8);
        var nowInChina = now.ToOffset(chinaStandardTime);
        DateTimeOffset refreshTime = new(nowInChina.Year, nowInChina.Month, nowInChina.Day, 6, 0, 0, chinaStandardTime);
        return refreshTime <= nowInChina ? refreshTime : refreshTime.AddDays(-1);
    }
    
    public async Task<OnlineTrack[]?> GetDailyMixAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_conStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        var now = DateTimeOffset.UtcNow;
        
        await using var idCmd = connection.CreateCommand();
        idCmd.CommandText = SQL.Personal.Get;
        idCmd.Parameters.AddWithValue("$id", DailyMixKey);
        idCmd.Parameters.AddWithValue("$minTime", GetDailyRecommendationRefreshTime(now).ToUnixTimeSeconds());
        idCmd.Parameters.AddWithValue("$version", Version.Personal.DailyMixCache);
        
        await using var idReader = await idCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await idReader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
        var payloadBytes = (byte[])idReader["Payload"];
        var ids = JsonSerializer.Deserialize(payloadBytes, NativeModelSerializationContext.Default.UInt64Array);
        if (ids is null || ids.Length == 0) return null;
        
        await using var trCmd = connection.CreateCommand();
        trCmd.CommandText = SQL.Track.Get;
        var idsJson = JsonSerializer.Serialize(ids, NativeModelSerializationContext.Default.UInt64Array);
        trCmd.Parameters.AddWithValue("$idsJson", idsJson);
        var trMvt = now.Subtract(TTL.Track).ToUnixTimeSeconds();
        trCmd.Parameters.AddWithValue("$minTime", trMvt);
        trCmd.Parameters.AddWithValue("$version", Version.TrackCache);
        
        var map = new Dictionary<ulong, OnlineTrack>(ids.Length);
        await using var alReader = await trCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await alReader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var id = unchecked((ulong)alReader.GetInt64(0));
            var alPayloadBytes = (byte[])alReader["Payload"];
            var track = JsonSerializer.Deserialize(alPayloadBytes, NativeModelSerializationContext.Default.OnlineTrack);
            if (track is not null) map[id] = track;
        }
        
        List<OnlineTrack> tracks = new();
        foreach (var id in ids)
        {
            if (map.TryGetValue(id, out var track)) tracks.Add(track);
            else return null;
        }
        return tracks.ToArray();
    }

    public async Task SaveDailyMixAsync(IReadOnlyList<OnlineTrack> tracks, CancellationToken cancellationToken = default)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using var idCmd = connection.CreateCommand();
            idCmd.Transaction = (SqliteTransaction)transaction;
            idCmd.CommandText = SQL.Personal.Upsert;

            idCmd.Parameters.AddWithValue("$id", DailyMixKey);
            var ids = tracks.Select(t => t.TrackId).ToArray();
            var idsJson = JsonSerializer.SerializeToUtf8Bytes(ids, NativeModelSerializationContext.Default.UInt64Array);
            idCmd.Parameters.AddWithValue("$payload", idsJson);
            idCmd.Parameters.AddWithValue("$updatedAt", now);
            idCmd.Parameters.AddWithValue("$version", Version.Personal.DailyMixCache);
            
            await idCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            
            var trCmd = connection.CreateCommand();
            trCmd.Transaction = (SqliteTransaction)transaction;
            trCmd.CommandText = SQL.Track.Upsert;
            var tId = trCmd.Parameters.Add("$id", SqliteType.Integer);
            var tPayload = trCmd.Parameters.Add("$payload", SqliteType.Blob);
            var tUpdatedAt = trCmd.Parameters.Add("$updatedAt", SqliteType.Integer);
            var tVersion = trCmd.Parameters.Add("$version", SqliteType.Integer);
            
            foreach (var track in tracks)
            {
                tId.Value = unchecked((long)track.TrackId);
                tPayload.Value = JsonSerializer.SerializeToUtf8Bytes(track, NativeModelSerializationContext.Default.OnlineTrack);
                tUpdatedAt.Value = now;
                tVersion.Value = Version.TrackCache;

                await trCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private const string DailyPlaylistsKey = "DailyPlaylists";

    public Task<OnlinePlaylistBrief[]?> GetDailyPlaylistsAsync(CancellationToken cancellationToken = default) =>
        GetPersonalPayloadAsync(
            DailyPlaylistsKey,
            GetDailyRecommendationRefreshTime(DateTimeOffset.UtcNow),
            Version.Personal.DailyPlaylistsCache,
            NativeModelSerializationContext.Default.OnlinePlaylistBriefArray,
            cancellationToken
        );

    public Task SaveDailyPlaylistsAsync(IReadOnlyList<OnlinePlaylistBrief> playlists, CancellationToken cancellationToken = default) =>
        SavePersonalPayloadAsync(
            DailyPlaylistsKey,
            playlists.ToArray(),
            Version.Personal.DailyPlaylistsCache,
            NativeModelSerializationContext.Default.OnlinePlaylistBriefArray,
            cancellationToken
        );

    private const string NewReleasesKey = "NewReleases";

    public Task<NewRelease[]?> GetNewReleasesAsync(CancellationToken cancellationToken = default) =>
        GetPersonalPayloadAsync(
            NewReleasesKey,
            DateTimeOffset.UtcNow.Subtract(TTL.Personal.NewReleases),
            Version.Personal.NewReleasesCache,
            NativeModelSerializationContext.Default.NewReleaseArray,
            cancellationToken
        );

    public Task SaveNewReleasesAsync(IReadOnlyList<NewRelease> releases, CancellationToken cancellationToken = default) =>
        SavePersonalPayloadAsync(
            NewReleasesKey,
            releases.ToArray(),
            Version.Personal.NewReleasesCache,
            NativeModelSerializationContext.Default.NewReleaseArray,
            cancellationToken
        );

    /// <summary>
    /// Reads a personal entry stored whole as one payload, or <see langword="null"/> when it is missing,
    /// was saved before <paramref name="validSince"/>, or has another version.
    /// </summary>
    private async Task<T?> GetPersonalPayloadAsync<T>(
        string key,
        DateTimeOffset validSince,
        int version,
        JsonTypeInfo<T> typeInfo,
        CancellationToken cancellationToken) where T : class
    {
        await using var connection = new SqliteConnection(_conStr);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = SQL.Personal.Get;
        cmd.Parameters.AddWithValue("$id", key);
        cmd.Parameters.AddWithValue("$minTime", validSince.ToUnixTimeSeconds());
        cmd.Parameters.AddWithValue("$version", version);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
        var payloadBytes = (byte[])reader["Payload"];
        return JsonSerializer.Deserialize(payloadBytes, typeInfo);
    }

    /// <summary>
    /// Replaces a personal entry stored whole as one payload.
    /// </summary>
    private async Task SavePersonalPayloadAsync<T>(
        string key,
        T payload,
        int version,
        JsonTypeInfo<T> typeInfo,
        CancellationToken cancellationToken)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var connection = new SqliteConnection(_conStr);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = connection.CreateCommand();
            cmd.CommandText = SQL.Personal.Upsert;
            cmd.Parameters.AddWithValue("$id", key);
            cmd.Parameters.AddWithValue("$payload", JsonSerializer.SerializeToUtf8Bytes(payload, typeInfo));
            cmd.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            cmd.Parameters.AddWithValue("$version", version);

            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }
}