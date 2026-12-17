using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SoundFlow.Enums;
using SoundFlow.Interfaces;
using SoundFlow.Structs;
using static Cirrus.Playback.Darwin.Interops.AudioToolboxInterop;

namespace Cirrus.Playback.Darwin.Codecs;

/// <summary>
/// macOS AudioToolbox (<c>ExtAudioFile</c>) <see cref="ISoundDecoder"/> implementation supporting
/// M4A (AAC / ALAC), MP4, ADTS AAC, AIFF, and CAF streams with native hardware/OS decoding,
/// channel conversion, and resampling to 32-bit float PCM.
/// </summary>
internal sealed unsafe class AudioToolboxDecoder : ISoundDecoder
{
    private readonly Lock _syncLock = new();
    private GCHandle _streamHandle;
    private nint _audioFile;
    private nint _extAudioFile;

    private readonly double _fileSampleRate;
    private readonly long _fileLengthFrames;
    private readonly int _targetSampleRate;
    private readonly int _targetChannels;

    private bool _reachedEof;
    private bool _eofSignaled;
    private int _disposed;

    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;
    public int Length { get; }
    public SampleFormat SampleFormat => SampleFormat.F32;
    public int Channels => _targetChannels;
    public int SampleRate => _targetSampleRate;

    public event EventHandler<System.EventArgs>? EndOfStreamReached;

    private AudioToolboxDecoder(
        GCHandle streamHandle,
        nint audioFile,
        nint extAudioFile,
        double fileSampleRate,
        long fileLengthFrames,
        int targetSampleRate,
        int targetChannels,
        int totalSamples)
    {
        _streamHandle = streamHandle;
        _audioFile = audioFile;
        _extAudioFile = extAudioFile;
        _fileSampleRate = fileSampleRate;
        _fileLengthFrames = fileLengthFrames;
        _targetSampleRate = targetSampleRate;
        _targetChannels = targetChannels;
        Length = totalSamples;
    }

    internal static AudioToolboxDecoder? TryCreate(
        Stream stream,
        AudioFormat? desiredFormat,
        uint fileTypeHint)
    {
        if (!stream.CanRead || !stream.CanSeek) return null;

        var originalPosition = stream.Position;
        var streamHandle = GCHandle.Alloc(stream);
        nint audioFile = 0;
        nint extAudioFile = 0;

        try
        {
            stream.Position = 0;
            var clientData = (void*)GCHandle.ToIntPtr(streamHandle);

            var status = AudioFileOpenWithCallbacks(
                clientData,
                &OnAudioFileRead,
                null,
                &OnAudioFileGetSize,
                null,
                fileTypeHint,
                out audioFile);

            if ((status != NoErr || audioFile == 0) && fileTypeHint != 0)
            {
                audioFile = 0;
                status = AudioFileOpenWithCallbacks(
                    clientData,
                    &OnAudioFileRead,
                    null,
                    &OnAudioFileGetSize,
                    null,
                    0,
                    out audioFile);
            }

            if (status != NoErr || audioFile == 0)
            {
                return null;
            }

            status = ExtAudioFileWrapAudioFileID(audioFile, 0, out extAudioFile);
            if (status != NoErr || extAudioFile == 0)
            {
                return null;
            }

            AudioStreamBasicDescription fileFormat = default;
            var formatSize = (uint)sizeof(AudioStreamBasicDescription);
            status = ExtAudioFileGetProperty(
                extAudioFile,
                ExtAudioFilePropertyFileDataFormat,
                ref formatSize,
                &fileFormat);

            if (status != NoErr || fileFormat.SampleRate <= 0 || fileFormat.ChannelsPerFrame == 0)
            {
                return null;
            }

            var targetSampleRate = desiredFormat is { SampleRate: > 0 } fmt
                ? fmt.SampleRate
                : (int)Math.Round(fileFormat.SampleRate);
            var targetChannels = desiredFormat is { Channels: > 0 } chFmt
                ? chFmt.Channels
                : (int)fileFormat.ChannelsPerFrame;

            var bytesPerFrame = (uint)(targetChannels * sizeof(float));
            var clientFormat = new AudioStreamBasicDescription
            {
                SampleRate = targetSampleRate,
                FormatID = AudioFormatLinearPCM,
                FormatFlags = AudioFormatFlagsNativeFloatPacked,
                BytesPerPacket = bytesPerFrame,
                FramesPerPacket = 1,
                BytesPerFrame = bytesPerFrame,
                ChannelsPerFrame = (uint)targetChannels,
                BitsPerChannel = 32,
                Reserved = 0
            };

            status = ExtAudioFileSetProperty(
                extAudioFile,
                ExtAudioFilePropertyClientDataFormat,
                (uint)sizeof(AudioStreamBasicDescription),
                &clientFormat);

            if (status != NoErr)
            {
                return null;
            }

            long fileLengthFrames = 0;
            var lengthSize = (uint)sizeof(long);
            if (ExtAudioFileGetProperty(
                    extAudioFile,
                    ExtAudioFilePropertyFileLengthFrames,
                    ref lengthSize,
                    &fileLengthFrames) != NoErr || fileLengthFrames < 0)
            {
                fileLengthFrames = 0;
            }

            var totalSamples = ComputeTotalSamples(
                fileLengthFrames,
                fileFormat.SampleRate,
                targetSampleRate,
                targetChannels);

            var decoder = new AudioToolboxDecoder(
                streamHandle,
                audioFile,
                extAudioFile,
                fileFormat.SampleRate,
                fileLengthFrames,
                targetSampleRate,
                targetChannels,
                totalSamples);

            // Ownership transferred to decoder.
            streamHandle = default;
            audioFile = 0;
            extAudioFile = 0;
            return decoder;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (extAudioFile != 0)
            {
                ExtAudioFileDispose(extAudioFile);
            }

            if (audioFile != 0)
            {
                AudioFileClose(audioFile);
            }

            if (streamHandle.IsAllocated)
            {
                streamHandle.Free();
                try { stream.Position = originalPosition; } catch { /* Ignored. */ }
            }
        }
    }

    public int Decode(Span<float> samples)
    {
        if (samples.IsEmpty) return 0;

        var requestedFrames = samples.Length / _targetChannels;
        if (requestedFrames <= 0) return 0;

        bool shouldRaiseEof = false;
        int totalFramesWritten = 0;

        lock (_syncLock)
        {
            if (IsDisposed || _extAudioFile == 0) return 0;

            if (_reachedEof)
            {
                if (!_eofSignaled)
                {
                    _eofSignaled = true;
                    shouldRaiseEof = true;
                }
            }
            else
            {
                fixed (float* samplesPtr = samples)
                {
                    while (totalFramesWritten < requestedFrames)
                    {
                        var remainingFrames = requestedFrames - totalFramesWritten;
                        var framesToRead = (uint)remainingFrames;
                        var writePtr = samplesPtr + (totalFramesWritten * _targetChannels);

                        var bufferList = new AudioBufferList
                        {
                            NumberBuffers = 1,
                            Buffer0 = new AudioBuffer
                            {
                                NumberChannels = (uint)_targetChannels,
                                DataByteSize = (uint)(remainingFrames * _targetChannels * sizeof(float)),
                                Data = writePtr
                            }
                        };

                        var status = ExtAudioFileRead(_extAudioFile, ref framesToRead, ref bufferList);
                        if (status != NoErr || framesToRead == 0)
                        {
                            _reachedEof = true;
                            if (!_eofSignaled)
                            {
                                _eofSignaled = true;
                                shouldRaiseEof = true;
                            }
                            break;
                        }

                        totalFramesWritten += (int)framesToRead;
                    }
                }
            }
        }

        if (shouldRaiseEof)
        {
            EndOfStreamReached?.Invoke(this, System.EventArgs.Empty);
        }

        return totalFramesWritten * _targetChannels;
    }

    public bool Seek(int offset)
    {
        lock (_syncLock)
        {
            if (IsDisposed || _extAudioFile == 0) return false;
            if (offset < 0) offset = 0;

            var targetFrame = offset / Math.Max(_targetChannels, 1);
            var fileFrame = Math.Abs(_fileSampleRate - _targetSampleRate) < 0.001
                ? targetFrame
                : (long)Math.Round(targetFrame * (_fileSampleRate / _targetSampleRate));

            if (_fileLengthFrames > 0)
            {
                fileFrame = Math.Clamp(fileFrame, 0L, _fileLengthFrames);
            }
            else if (fileFrame < 0)
            {
                fileFrame = 0;
            }

            var status = ExtAudioFileSeek(_extAudioFile, fileFrame);
            if (status != NoErr) return false;

            _reachedEof = false;
            _eofSignaled = false;
            return true;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        lock (_syncLock)
        {
            var extFile = _extAudioFile;
            _extAudioFile = 0;
            var file = _audioFile;
            _audioFile = 0;

            if (extFile != 0)
            {
                ExtAudioFileDispose(extFile);
            }

            if (file != 0)
            {
                AudioFileClose(file);
            }

            // Free GCHandle only after both ExtAudioFile and AudioFile have been closed;
            // do not dispose the underlying caller-owned System.IO.Stream here.
            if (_streamHandle.IsAllocated)
            {
                _streamHandle.Free();
            }
        }
    }

    private static int ComputeTotalSamples(
        long fileLengthFrames,
        double fileSampleRate,
        int targetSampleRate,
        int targetChannels)
    {
        if (fileLengthFrames <= 0 || fileSampleRate <= 0) return 0;

        var targetFrames = Math.Abs(fileSampleRate - targetSampleRate) < 0.001
            ? fileLengthFrames
            : (long)Math.Round(fileLengthFrames * (targetSampleRate / fileSampleRate));

        var totalSamples = targetFrames * targetChannels;
        if (totalSamples <= 0) return 0;
        return totalSamples > int.MaxValue ? int.MaxValue : (int)totalSamples;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnAudioFileRead(
        void* inClientData,
        long inPosition,
        uint requestCount,
        void* buffer,
        uint* actualCount)
    {
        if (actualCount != null) *actualCount = 0;
        if (inClientData == null || buffer == null) return ParamErr;
        if (inPosition < 0) return AudioFilePositionError;

        try
        {
            if (GCHandle.FromIntPtr((nint)inClientData).Target is not Stream stream)
            {
                return ParamErr;
            }

            var length = stream.Length;
            if (inPosition >= length)
            {
                return AudioFileEndOfFileError;
            }

            if (requestCount == 0)
            {
                return NoErr;
            }

            if (stream.Position != inPosition)
            {
                stream.Position = inPosition;
            }

            var toRead = (int)Math.Min(requestCount, int.MaxValue);
            var destination = new Span<byte>(buffer, toRead);
            var totalRead = 0;

            while (totalRead < destination.Length)
            {
                var read = stream.Read(destination[totalRead..]);
                if (read <= 0) break;
                totalRead += read;
            }

            if (actualCount != null) *actualCount = (uint)totalRead;
            return totalRead == 0 ? AudioFileEndOfFileError : NoErr;
        }
        catch
        {
            return IoErr;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static long OnAudioFileGetSize(void* inClientData)
    {
        if (inClientData == null) return 0;

        try
        {
            return GCHandle.FromIntPtr((nint)inClientData).Target is Stream stream
                ? stream.Length
                : 0;
        }
        catch
        {
            return 0;
        }
    }
}
