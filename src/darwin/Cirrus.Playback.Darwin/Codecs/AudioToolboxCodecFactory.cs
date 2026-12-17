using SoundFlow.Interfaces;
using SoundFlow.Structs;
using static Cirrus.Playback.Darwin.Interops.AudioToolboxInterop;

namespace Cirrus.Playback.Darwin.Codecs;

/// <summary>
/// macOS SoundFlow <see cref="ICodecFactory"/> powered by AudioToolbox (<c>ExtAudioFile</c>),
/// enabling native decoding of M4A (AAC / ALAC), MP4, ADTS AAC, AIFF, and CAF streams.
/// </summary>
public sealed class AudioToolboxCodecFactory : ICodecFactory
{
    private static readonly string[] SupportedFormats = ["m4a", "mp4", "aac", "alac", "adts", "aiff", "aif", "caf"];

    public string FactoryId => "cirrus.darwin.audiotoolbox";

    public IReadOnlyCollection<string> SupportedFormatIds => SupportedFormats;

    public int Priority => 10;

    public ISoundDecoder? CreateDecoder(Stream stream, string formatId, AudioFormat format)
    {
        if (!stream.CanRead || !stream.CanSeek) return null;

        var fileTypeHint = formatId.ToLowerInvariant() switch
        {
            "m4a" or "alac" => AudioFileM4AType,
            "mp4" => AudioFileMPEG4Type,
            "aac" or "adts" => AudioFileAACADTSType,
            "aiff" or "aif" => AudioFileAIFFType,
            "caf" => AudioFileCAFType,
            _ => ProbeFileTypeHint(stream)
        };

        if (fileTypeHint == 0) return null;
        return AudioToolboxDecoder.TryCreate(stream, format, fileTypeHint);
    }

    public ISoundDecoder? TryCreateDecoder(
        Stream stream,
        out AudioFormat detectedFormat,
        AudioFormat? hintFormat = null)
    {
        detectedFormat = default;
        if (!stream.CanRead || !stream.CanSeek) return null;

        var fileTypeHint = ProbeFileTypeHint(stream);
        if (fileTypeHint == 0) return null;

        var decoder = AudioToolboxDecoder.TryCreate(stream, hintFormat, fileTypeHint);
        if (decoder is null) return null;

        detectedFormat = new AudioFormat
        {
            Format = decoder.SampleFormat,
            SampleRate = decoder.SampleRate,
            Channels = decoder.Channels,
            Layout = AudioFormat.GetLayoutFromChannels(decoder.Channels)
        };
        return decoder;
    }

    public ISoundEncoder? CreateEncoder(Stream stream, string formatId, AudioFormat format) => null;

    private static uint ProbeFileTypeHint(Stream stream)
    {
        var originalPosition = stream.Position;
        try
        {
            stream.Position = 0;
            Span<byte> header = stackalloc byte[12];
            var read = stream.Read(header);
            if (read < 4) return 0;

            // Core Audio Format: "caff"
            if (header[0] == (byte)'c' &&
                header[1] == (byte)'a' &&
                header[2] == (byte)'f' &&
                header[3] == (byte)'f')
            {
                return AudioFileCAFType;
            }

            // ISO Base Media File Format (M4A / MP4 / ALAC): bytes 4..7 == "ftyp"
            if (read >= 8 &&
                header[4] == (byte)'f' &&
                header[5] == (byte)'t' &&
                header[6] == (byte)'y' &&
                header[7] == (byte)'p')
            {
                if (read >= 12 &&
                    header[8] == (byte)'M' &&
                    header[9] == (byte)'4' &&
                    (header[10] == (byte)'A' || header[10] == (byte)'B'))
                {
                    return AudioFileM4AType;
                }

                return AudioFileMPEG4Type;
            }

            // AIFF / AIFC: "FORM....AIFF" or "FORM....AIFC"
            if (read >= 12 &&
                header[0] == (byte)'F' &&
                header[1] == (byte)'O' &&
                header[2] == (byte)'R' &&
                header[3] == (byte)'M' &&
                header[8] == (byte)'A' &&
                header[9] == (byte)'I' &&
                header[10] == (byte)'F')
            {
                if (header[11] == (byte)'F') return AudioFileAIFFType;
                if (header[11] == (byte)'C') return AudioFileAIFCType;
            }

            // Raw ADTS AAC sync word: 12-bit 0xFFF with layer bits == 00
            if (header[0] == 0xFF && (header[1] & 0xF6) == 0xF0)
            {
                return AudioFileAACADTSType;
            }

            return 0;
        }
        finally
        {
            stream.Position = originalPosition;
        }
    }
}
