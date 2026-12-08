using Windows.Storage.Streams;
using SoundFlow.Enums;
using SoundFlow.Interfaces;
using SoundFlow.Structs;
using static Cirrus.Playback.Windows.Interops.MediaFoundationInterop;

namespace Cirrus.Playback.Windows.Codecs;

/// <summary>
/// Windows Media Foundation <see cref="ISoundDecoder"/> implementation supporting M4A (AAC / ALAC),
/// MP4, ADTS AAC, and WMA streams with on-the-fly channel conversion and linear resampling.
/// </summary>
internal sealed unsafe class MediaFoundationDecoder : ISoundDecoder
{
    private readonly Lock _syncLock = new();
    private readonly IRandomAccessStream _randomAccessStream;
    private nint _byteStream;
    private nint _sourceReader;

    private int _sourceSampleRate;
    private int _sourceChannels;
    private readonly int _targetSampleRate;
    private readonly int _targetChannels;

    // Buffered decoded samples already converted to target format (targetSampleRate, targetChannels).
    private float[] _pendingBuffer = [];
    private int _pendingReadOffset;
    private int _pendingValidCount;

    // Resampler state (in targetChannels, at sourceSampleRate -> targetSampleRate).
    private float[] _resampleInputBuffer = [];
    private int _resampleInputFrames;
    private double _resamplePhase;
    private bool _sourceReachedEof;
    private bool _eofSignaled;
    private int _disposed;

    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;
    public int Length { get; }
    public SampleFormat SampleFormat => SampleFormat.F32;
    public int Channels => _targetChannels;
    public int SampleRate => _targetSampleRate;

    public event EventHandler<System.EventArgs>? EndOfStreamReached;

    private MediaFoundationDecoder(
        IRandomAccessStream randomAccessStream,
        nint byteStream,
        nint sourceReader,
        int sourceSampleRate,
        int sourceChannels,
        int targetSampleRate,
        int targetChannels,
        int totalSamples)
    {
        _randomAccessStream = randomAccessStream;
        _byteStream = byteStream;
        _sourceReader = sourceReader;
        _sourceSampleRate = sourceSampleRate;
        _sourceChannels = sourceChannels;
        _targetSampleRate = targetSampleRate;
        _targetChannels = targetChannels;
        Length = totalSamples;
    }

    internal static MediaFoundationDecoder? TryCreate(
        Stream stream,
        AudioFormat? desiredFormat,
        string? mimeTypeHint)
    {
        if (!stream.CanRead || !stream.CanSeek) return null;

        IRandomAccessStream? ras = null;
        nint punkRas = 0;
        nint byteStream = 0;
        nint sourceReader = 0;
        nint partialType = 0;
        nint actualType = 0;

        try
        {
            EnsureMediaFoundationStarted();

            stream.Position = 0;
            ras = stream.AsRandomAccessStream();
            punkRas = WinRT.MarshalInterface<IRandomAccessStream>.FromManaged(ras);
            if (punkRas == 0) return null;

            if (MFCreateMFByteStreamOnStreamEx(punkRas, out byteStream) < 0 || byteStream == 0)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(mimeTypeHint) &&
                QueryInterface(byteStream, IID_IMFAttributes, out var byteStreamAttrs) >= 0 &&
                byteStreamAttrs != 0)
            {
                try
                {
                    Attributes_SetString(byteStreamAttrs, MF_BYTESTREAM_CONTENT_TYPE, mimeTypeHint);
                }
                finally
                {
                    Release(byteStreamAttrs);
                }
            }

            if (MFCreateSourceReaderFromByteStream(byteStream, 0, out sourceReader) < 0 || sourceReader == 0)
            {
                return null;
            }

            // Select only the first audio stream.
            SourceReader_SetStreamSelection(sourceReader, MF_SOURCE_READER_ALL_STREAMS, false);
            if (SourceReader_SetStreamSelection(sourceReader, MF_SOURCE_READER_FIRST_AUDIO_STREAM, true) < 0)
            {
                return null;
            }

            // Request uncompressed 32-bit IEEE float PCM output.
            if (MFCreateMediaType(out partialType) < 0 || partialType == 0) return null;
            Attributes_SetGUID(partialType, MF_MT_MAJOR_TYPE, MFMediaType_Audio);
            Attributes_SetGUID(partialType, MF_MT_SUBTYPE, MFAudioFormat_Float);
            Attributes_SetUINT32(partialType, MF_MT_AUDIO_BITS_PER_SAMPLE, 32);

            if (SourceReader_SetCurrentMediaType(sourceReader, MF_SOURCE_READER_FIRST_AUDIO_STREAM, partialType) < 0)
            {
                return null;
            }

            if (SourceReader_GetCurrentMediaType(sourceReader, MF_SOURCE_READER_FIRST_AUDIO_STREAM, out actualType) < 0 ||
                actualType == 0)
            {
                return null;
            }

            if (Attributes_GetUINT32(actualType, MF_MT_AUDIO_SAMPLES_PER_SECOND, out var srcRate) < 0 ||
                Attributes_GetUINT32(actualType, MF_MT_AUDIO_NUM_CHANNELS, out var srcChannels) < 0 ||
                srcRate == 0 || srcChannels == 0)
            {
                return null;
            }

            var targetSampleRate = desiredFormat is { SampleRate: > 0 } fmt ? fmt.SampleRate : (int)srcRate;
            var targetChannels = desiredFormat is { Channels: > 0 } chFmt ? chFmt.Channels : (int)srcChannels;

            var totalSamples = ReadTotalSamples(sourceReader, targetSampleRate, targetChannels);

            var decoder = new MediaFoundationDecoder(
                ras,
                byteStream,
                sourceReader,
                (int)srcRate,
                (int)srcChannels,
                targetSampleRate,
                targetChannels,
                totalSamples);

            // Ownership transferred to decoder.
            ras = null;
            byteStream = 0;
            sourceReader = 0;
            return decoder;
        }
        catch
        {
            return null;
        }
        finally
        {
            Release(actualType);
            Release(partialType);
            Release(sourceReader);
            Release(byteStream);
            Release(punkRas);
            // Note: Do NOT dispose ras on failure as it wraps the caller's stream.
            _ = ras;
        }
    }

    public int Decode(Span<float> samples)
    {
        if (samples.IsEmpty) return 0;

        bool shouldRaiseEof = false;
        int totalWritten = 0;

        lock (_syncLock)
        {
            if (IsDisposed || _sourceReader == 0) return 0;

            while (totalWritten < samples.Length)
            {
                if (_pendingValidCount > 0)
                {
                    var toCopy = Math.Min(_pendingValidCount, samples.Length - totalWritten);
                    _pendingBuffer.AsSpan(_pendingReadOffset, toCopy).CopyTo(samples.Slice(totalWritten, toCopy));
                    _pendingReadOffset += toCopy;
                    _pendingValidCount -= toCopy;
                    totalWritten += toCopy;
                    if (_pendingValidCount == 0)
                    {
                        _pendingReadOffset = 0;
                    }
                    continue;
                }

                if (_sourceReachedEof)
                {
                    if (!_eofSignaled)
                    {
                        _eofSignaled = true;
                        shouldRaiseEof = true;
                    }
                    break;
                }

                if (!ReadNextConvertedChunkLocked())
                {
                    _sourceReachedEof = true;
                }
            }
        }

        if (shouldRaiseEof)
        {
            EndOfStreamReached?.Invoke(this, System.EventArgs.Empty);
        }

        return totalWritten;
    }

    public bool Seek(int offset)
    {
        lock (_syncLock)
        {
            if (IsDisposed || _sourceReader == 0) return false;
            if (offset < 0) offset = 0;

            var targetFrame = offset / Math.Max(_targetChannels, 1);
            var position100ns = (long)Math.Round((double)targetFrame / _targetSampleRate * 10_000_000d);

            SourceReader_Flush(_sourceReader, MF_SOURCE_READER_FIRST_AUDIO_STREAM);
            var hr = SourceReader_SetCurrentPosition(_sourceReader, position100ns);
            if (hr < 0) return false;

            _pendingReadOffset = 0;
            _pendingValidCount = 0;
            _resampleInputFrames = 0;
            _resamplePhase = 0d;
            _sourceReachedEof = false;
            _eofSignaled = false;
            return true;
        }
    }

    private bool ReadNextConvertedChunkLocked()
    {
        while (true)
        {
            var hr = SourceReader_ReadSample(
                _sourceReader,
                MF_SOURCE_READER_FIRST_AUDIO_STREAM,
                0,
                out _,
                out var streamFlags,
                out _,
                out var sample);

            if (hr < 0)
            {
                Release(sample);
                return false;
            }

            if ((streamFlags & MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED) != 0)
            {
                RefreshSourceMediaTypeLocked();
            }

            if ((streamFlags & MF_SOURCE_READERF_ENDOFSTREAM) != 0)
            {
                Release(sample);
                return FlushRemainingResampleTailLocked();
            }

            if (sample == 0)
            {
                continue;
            }

            try
            {
                if (Sample_ConvertToContiguousBuffer(sample, out var buffer) < 0 || buffer == 0)
                {
                    continue;
                }

                try
                {
                    if (MediaBuffer_Lock(buffer, out var dataPtr, out _, out var byteLength) < 0 ||
                        dataPtr == null || byteLength < sizeof(float))
                    {
                        continue;
                    }

                    try
                    {
                        var floatCount = (int)(byteLength / sizeof(float));
                        var srcSpan = new ReadOnlySpan<float>(dataPtr, floatCount);
                        ProcessSourceFloatsLocked(srcSpan);
                        if (_pendingValidCount > 0)
                        {
                            return true;
                        }
                    }
                    finally
                    {
                        MediaBuffer_Unlock(buffer);
                    }
                }
                finally
                {
                    Release(buffer);
                }
            }
            finally
            {
                Release(sample);
            }
        }
    }

    private void RefreshSourceMediaTypeLocked()
    {
        if (SourceReader_GetCurrentMediaType(_sourceReader, MF_SOURCE_READER_FIRST_AUDIO_STREAM, out var mt) < 0 ||
            mt == 0)
        {
            return;
        }

        try
        {
            if (Attributes_GetUINT32(mt, MF_MT_AUDIO_SAMPLES_PER_SECOND, out var rate) >= 0 && rate > 0)
            {
                _sourceSampleRate = (int)rate;
            }

            if (Attributes_GetUINT32(mt, MF_MT_AUDIO_NUM_CHANNELS, out var channels) >= 0 && channels > 0)
            {
                _sourceChannels = (int)channels;
            }
        }
        finally
        {
            Release(mt);
        }
    }

    private void ProcessSourceFloatsLocked(ReadOnlySpan<float> source)
    {
        var srcFrames = source.Length / _sourceChannels;
        if (srcFrames <= 0) return;

        // Fast path: exact match on both sample rate and channel count.
        if (_sourceSampleRate == _targetSampleRate && _sourceChannels == _targetChannels)
        {
            var sampleCount = srcFrames * _targetChannels;
            EnsurePendingCapacity(sampleCount);
            source[..sampleCount].CopyTo(_pendingBuffer);
            _pendingReadOffset = 0;
            _pendingValidCount = sampleCount;
            return;
        }

        // Convert channels into _resampleInputBuffer (appending after any carried-over frame for resampling).
        var neededFrames = _resampleInputFrames + srcFrames;
        var neededSamples = neededFrames * _targetChannels;
        if (_resampleInputBuffer.Length < neededSamples)
        {
            Array.Resize(ref _resampleInputBuffer, Math.Max(neededSamples, _resampleInputBuffer.Length * 2));
        }

        ConvertChannels(
            source,
            srcFrames,
            _sourceChannels,
            _resampleInputBuffer.AsSpan(_resampleInputFrames * _targetChannels, srcFrames * _targetChannels),
            _targetChannels);
        _resampleInputFrames = neededFrames;

        // Fast path: channel conversion only, same sample rate.
        if (_sourceSampleRate == _targetSampleRate)
        {
            var outSamples = _resampleInputFrames * _targetChannels;
            EnsurePendingCapacity(outSamples);
            _resampleInputBuffer.AsSpan(0, outSamples).CopyTo(_pendingBuffer);
            _pendingReadOffset = 0;
            _pendingValidCount = outSamples;
            _resampleInputFrames = 0;
            return;
        }

        // Streaming linear interpolation resampling from _sourceSampleRate -> _targetSampleRate.
        if (_resampleInputFrames < 2) return;

        var step = (double)_sourceSampleRate / _targetSampleRate;
        var maxOutFrames = (int)Math.Ceiling((_resampleInputFrames - 1 - _resamplePhase) / step) + 1;
        if (maxOutFrames <= 0) return;

        EnsurePendingCapacity(maxOutFrames * _targetChannels);
        var outIndex = 0;

        while (true)
        {
            var frame0 = (int)_resamplePhase;
            var frame1 = frame0 + 1;
            if (frame1 >= _resampleInputFrames) break;

            var frac = (float)(_resamplePhase - frame0);
            var base0 = frame0 * _targetChannels;
            var base1 = frame1 * _targetChannels;

            for (var ch = 0; ch < _targetChannels; ch++)
            {
                var s0 = _resampleInputBuffer[base0 + ch];
                var s1 = _resampleInputBuffer[base1 + ch];
                _pendingBuffer[outIndex++] = s0 + (s1 - s0) * frac;
            }

            _resamplePhase += step;
        }

        // Keep remaining tail frames (at least 1 frame) for seamless continuity into the next chunk.
        var consumedFrames = (int)_resamplePhase;
        if (consumedFrames > 0)
        {
            var remainingFrames = _resampleInputFrames - consumedFrames;
            if (remainingFrames > 0)
            {
                Array.Copy(
                    _resampleInputBuffer,
                    consumedFrames * _targetChannels,
                    _resampleInputBuffer,
                    0,
                    remainingFrames * _targetChannels);
            }

            _resampleInputFrames = Math.Max(remainingFrames, 0);
            _resamplePhase -= consumedFrames;
        }

        _pendingReadOffset = 0;
        _pendingValidCount = outIndex;
    }

    private bool FlushRemainingResampleTailLocked()
    {
        if (_resampleInputFrames <= 0) return false;

        var outSamples = _targetChannels;
        EnsurePendingCapacity(outSamples);
        var lastFrameOffset = (_resampleInputFrames - 1) * _targetChannels;
        _resampleInputBuffer.AsSpan(lastFrameOffset, outSamples).CopyTo(_pendingBuffer);
        _resampleInputFrames = 0;
        _resamplePhase = 0d;
        _pendingReadOffset = 0;
        _pendingValidCount = outSamples;
        return true;
    }

    private void EnsurePendingCapacity(int requiredSamples)
    {
        if (_pendingBuffer.Length < requiredSamples)
        {
            _pendingBuffer = new float[Math.Max(requiredSamples, _pendingBuffer.Length * 2)];
        }
    }

    private static void ConvertChannels(
        ReadOnlySpan<float> src,
        int frameCount,
        int srcChannels,
        Span<float> dst,
        int dstChannels)
    {
        if (srcChannels == dstChannels)
        {
            src[..(frameCount * dstChannels)].CopyTo(dst);
            return;
        }

        if (srcChannels == 1 && dstChannels == 2)
        {
            for (var i = 0; i < frameCount; i++)
            {
                var s = src[i];
                dst[i * 2] = s;
                dst[i * 2 + 1] = s;
            }
            return;
        }

        if (srcChannels >= 2 && dstChannels == 2)
        {
            // Stereo front-L/R extraction (or center-mixed downmix for 5.1/surround).
            var hasCenter = srcChannels >= 3;
            for (var i = 0; i < frameCount; i++)
            {
                var baseIdx = i * srcChannels;
                var l = src[baseIdx];
                var r = src[baseIdx + 1];
                if (hasCenter)
                {
                    var c = src[baseIdx + 2] * 0.70710678f;
                    l = Math.Clamp(l + c, -1f, 1f);
                    r = Math.Clamp(r + c, -1f, 1f);
                }
                dst[i * 2] = l;
                dst[i * 2 + 1] = r;
            }
            return;
        }

        if (dstChannels == 1)
        {
            var inv = 1f / srcChannels;
            for (var i = 0; i < frameCount; i++)
            {
                var baseIdx = i * srcChannels;
                float sum = 0f;
                for (var ch = 0; ch < srcChannels; ch++) sum += src[baseIdx + ch];
                dst[i] = sum * inv;
            }
            return;
        }

        var copyCh = Math.Min(srcChannels, dstChannels);
        dst.Clear();
        for (var i = 0; i < frameCount; i++)
        {
            var sBase = i * srcChannels;
            var dBase = i * dstChannels;
            for (var ch = 0; ch < copyCh; ch++)
            {
                dst[dBase + ch] = src[sBase + ch];
            }
        }
    }

    private static int ReadTotalSamples(nint sourceReader, int targetSampleRate, int targetChannels)
    {
        if (SourceReader_GetPresentationAttribute(
                sourceReader,
                MF_SOURCE_READER_MEDIASOURCE,
                MF_PD_DURATION,
                out var pv) < 0)
        {
            return 0;
        }

        try
        {
            ulong duration100ns = pv.vt switch
            {
                VT_UI8 => pv.uhVal,
                VT_I8 when pv.hVal > 0 => (ulong)pv.hVal,
                _ => 0
            };

            if (duration100ns == 0) return 0;

            var durationSeconds = duration100ns / 10_000_000d;
            var totalSamples = (long)Math.Round(durationSeconds * targetSampleRate) * targetChannels;
            return totalSamples > int.MaxValue ? int.MaxValue : (int)totalSamples;
        }
        finally
        {
            PropVariantClear(ref pv);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        lock (_syncLock)
        {
            var reader = _sourceReader;
            _sourceReader = 0;
            var bs = _byteStream;
            _byteStream = 0;

            Release(reader);
            Release(bs);

            // Keep _randomAccessStream referenced until COM interfaces are released;
            // do not dispose the underlying caller-owned System.IO.Stream here.
            GC.KeepAlive(_randomAccessStream);
        }
    }
}
