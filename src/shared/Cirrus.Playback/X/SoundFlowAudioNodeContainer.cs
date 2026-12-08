using Cirrus.Models.Business.Playback;
using Cirrus.Models.Shared.Track;
using Cirrus.Playback.Primitives;
using SoundFlow.Abstracts;
using SoundFlow.Components;
using SoundFlow.Providers;
using SoundFlow.Structs;

namespace Cirrus.Playback.X;

/// <summary>
/// LRU cache and async loader for <see cref="SoundFlowAudioNode{TTrackIdentifier}"/> instances.
/// Loads remote HTTP(S) audio into a seekable stream (spilling large files to auto-deleted temp files)
/// or opens local file URIs directly so SoundFlow's audio thread never blocks on network I/O.
/// </summary>
internal sealed class SoundFlowAudioNodeContainer : IDisposable
{
    private readonly List<SoundFlowAudioNode<ulong>> _nodes = [];
    private readonly SemaphoreSlim _cacheSemaphore = new(1, 1);
    private readonly AudioEngine _engine;
    private readonly AudioFormat _format;
    private readonly IAudioSourceResolver<ulong> _sourceResolver;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly int _capacity;
    private readonly long _inMemoryThresholdBytes;
    private int _disposed;

    public SoundFlowAudioNodeContainer(
        AudioEngine engine,
        AudioFormat format,
        IAudioSourceResolver<ulong> sourceResolver,
        HttpClient? httpClient,
        int capacity,
        long inMemoryThresholdBytes)
    {
        _engine = engine;
        _format = format;
        _sourceResolver = sourceResolver;
        _ownsHttpClient = httpClient is null;
        _httpClient = httpClient ?? new HttpClient();
        _capacity = Math.Max(capacity, 3);
        _inMemoryThresholdBytes = Math.Max(inMemoryThresholdBytes, 1024L * 1024);
    }

    /// <summary>
    /// Returns a warm cached audio node or downloads and decodes a new one for the specified track.
    /// </summary>
    public async Task<SoundFlowAudioNode<ulong>?> GetAudioNodeAsync(
        IAudioTrack<ulong> track,
        AudioQuality audioQuality,
        CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _disposed) != 0) return null;

        // 1. Fast path: check LRU cache under lock.
        await _cacheSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_nodes.FirstOrDefault(n =>
                    !n.IsDisposed &&
                    n.Track.TrackId == track.TrackId &&
                    n.AudioQuality == audioQuality &&
                    !n.IsAttached) is { } cached)
            {
                cached.Stop();
                cached.Seek(TimeSpan.Zero);
                cached.SetGain(1d);
                cached.Touch();
                return cached;
            }
        }
        finally
        {
            _cacheSemaphore.Release();
        }

        // 2. Slow path: resolve URI and download/open stream outside cache lock (cancellable!).
        Stream? backingStream = null;
        StreamDataProvider? dataProvider = null;
        SoundPlayer? player = null;

        try
        {
            var audioUri = await _sourceResolver
                .ResolveAudioUriAsync(track, audioQuality, cancellationToken)
                .ConfigureAwait(false);
            if (audioUri is null) return null;

            backingStream = await OpenSeekableAudioStreamAsync(audioUri, cancellationToken).ConfigureAwait(false);
            if (backingStream is null) return null;

            cancellationToken.ThrowIfCancellationRequested();

            // Construct SoundFlow decoder & player off the UI thread.
            dataProvider = new StreamDataProvider(_engine, _format, backingStream);
            player = new SoundPlayer(_engine, _format, dataProvider);

            var newNode = new SoundFlowAudioNode<ulong>(track, audioQuality, player, dataProvider, backingStream);
            // Ownership transferred to newNode.
            backingStream = null;
            dataProvider = null;
            player = null;

            // 3. Insert into cache and evict LRU detached nodes beyond capacity.
            await _cacheSemaphore.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                if (Volatile.Read(ref _disposed) != 0 || cancellationToken.IsCancellationRequested)
                {
                    newNode.Dispose();
                    return null;
                }

                _nodes.Add(newNode);
                EvictOverflowNodesLocked();
                return newNode;
            }
            finally
            {
                _cacheSemaphore.Release();
            }
        }
        catch (OperationCanceledException)
        {
            CleanupPartial(player, dataProvider, backingStream);
            return null;
        }
        catch
        {
            CleanupPartial(player, dataProvider, backingStream);
            return null;
        }
    }

    private void EvictOverflowNodesLocked()
    {
        var detached = _nodes.Where(static n => !n.IsAttached).ToArray();
        if (detached.Length <= _capacity) return;

        var nodesToRemove = detached
            .OrderBy(static n => n.LastAccessTime)
            .Take(detached.Length - _capacity)
            .ToArray();

        foreach (var node in nodesToRemove)
        {
            _nodes.Remove(node);
            try
            {
                node.Dispose();
            }
            catch
            {
                // Ignored.
            }
        }
    }

    private async Task<Stream?> OpenSeekableAudioStreamAsync(Uri audioUri, CancellationToken cancellationToken)
    {
        if (audioUri.IsFile)
        {
            var path = audioUri.LocalPath;
            if (!File.Exists(path)) return null;
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.RandomAccess);
        }

        if (!audioUri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !audioUri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        using var response = await _httpClient
            .GetAsync(audioUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var networkStream = await response.Content
            .ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);

        var contentLength = response.Content.Headers.ContentLength;
        if (contentLength.HasValue && contentLength.Value > _inMemoryThresholdBytes)
        {
            return await CopyToTempFileStreamAsync(networkStream, cancellationToken).ConfigureAwait(false);
        }

        var initialCapacity = contentLength is > 0 and <= int.MaxValue ? (int)contentLength.Value : 0;
        var memoryStream = new MemoryStream(initialCapacity);
        var buffer = new byte[81920];

        try
        {
            while (true)
            {
                var bytesRead = await networkStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (bytesRead == 0) break;

                if (memoryStream.Length + bytesRead > _inMemoryThresholdBytes)
                {
                    // Spill over to an auto-deleted temp file to bound memory usage for large lossless/Hi-Res tracks.
                    var tempStream = CreateTempAudioFileStream();
                    try
                    {
                        memoryStream.Position = 0;
                        await memoryStream.CopyToAsync(tempStream, cancellationToken).ConfigureAwait(false);
                        await memoryStream.DisposeAsync().ConfigureAwait(false);
                        memoryStream = null;

                        await tempStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
                        await networkStream.CopyToAsync(tempStream, cancellationToken).ConfigureAwait(false);
                        tempStream.Position = 0;
                        return tempStream;
                    }
                    catch
                    {
                        await tempStream.DisposeAsync().ConfigureAwait(false);
                        throw;
                    }
                }

                memoryStream.Write(buffer, 0, bytesRead);
            }

            memoryStream.Position = 0;
            return memoryStream;
        }
        catch
        {
            if (memoryStream is not null)
            {
                await memoryStream.DisposeAsync().ConfigureAwait(false);
            }
            throw;
        }
    }

    private static async Task<FileStream> CopyToTempFileStreamAsync(
        Stream source,
        CancellationToken cancellationToken)
    {
        var tempStream = CreateTempAudioFileStream();
        try
        {
            await source.CopyToAsync(tempStream, cancellationToken).ConfigureAwait(false);
            tempStream.Position = 0;
            return tempStream;
        }
        catch
        {
            await tempStream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static FileStream CreateTempAudioFileStream()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "Cirrus", "NocturneAudio");
        Directory.CreateDirectory(tempDir);
        var tempFilePath = Path.Combine(tempDir, $"{Guid.NewGuid():N}.tmp");
        return new FileStream(
            tempFilePath,
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            65536,
            FileOptions.DeleteOnClose | FileOptions.RandomAccess);
    }

    private static void CleanupPartial(SoundPlayer? player, StreamDataProvider? provider, Stream? stream)
    {
        try { player?.Dispose(); } catch { /* Ignored. */ }
        try { provider?.Dispose(); } catch { /* Ignored. */ }
        try { stream?.Dispose(); } catch { /* Ignored. */ }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        _cacheSemaphore.Wait();
        try
        {
            foreach (var node in _nodes)
            {
                try { node.Dispose(); } catch { /* Ignored. */ }
            }
            _nodes.Clear();
        }
        finally
        {
            _cacheSemaphore.Release();
            _cacheSemaphore.Dispose();
        }

        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}
