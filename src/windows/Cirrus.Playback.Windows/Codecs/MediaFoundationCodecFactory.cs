using SoundFlow.Interfaces;
using SoundFlow.Structs;

namespace Cirrus.Playback.Windows.Codecs;

/// <summary>
/// Windows-only SoundFlow <see cref="ICodecFactory"/> powered by Windows Media Foundation,
/// enabling native decoding of M4A (AAC / ALAC), MP4, ADTS AAC, and WMA streams.
/// </summary>
public sealed class MediaFoundationCodecFactory : ICodecFactory
{
    private static readonly string[] SupportedFormats = ["m4a", "mp4", "aac", "alac", "wma", "adts"];

    private static readonly byte[] AsfHeaderSignature =
        [0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C];

    public string FactoryId => "cirrus.windows.mediafoundation";

    public IReadOnlyCollection<string> SupportedFormatIds => SupportedFormats;

    public int Priority => 10;

    public ISoundDecoder? CreateDecoder(Stream stream, string formatId, AudioFormat format)
    {
        if (!stream.CanRead || !stream.CanSeek) return null;

        var mimeHint = formatId.ToLowerInvariant() switch
        {
            "m4a" or "mp4" or "alac" => "audio/mp4",
            "aac" or "adts" => "audio/aac",
            "wma" => "audio/x-ms-wma",
            _ => ProbeMimeType(stream)
        };

        return MediaFoundationDecoder.TryCreate(stream, format, mimeHint);
    }

    public ISoundDecoder? TryCreateDecoder(
        Stream stream,
        out AudioFormat detectedFormat,
        AudioFormat? hintFormat = null)
    {
        detectedFormat = default;
        if (!stream.CanRead || !stream.CanSeek) return null;

        var mimeHint = ProbeMimeType(stream);
        if (mimeHint is null) return null;

        var decoder = MediaFoundationDecoder.TryCreate(stream, hintFormat, mimeHint);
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

    private static string? ProbeMimeType(Stream stream)
    {
        var originalPosition = stream.Position;
        try
        {
            stream.Position = 0;
            Span<byte> header = stackalloc byte[16];
            var read = stream.Read(header);
            if (read < 8) return null;

            // ISO Base Media File Format (M4A / MP4 / ALAC): bytes 4..7 == "ftyp"
            if (header[4] == (byte)'f' &&
                header[5] == (byte)'t' &&
                header[6] == (byte)'y' &&
                header[7] == (byte)'p')
            {
                return "audio/mp4";
            }

            // Raw ADTS AAC sync word: 12-bit 0xFFF with layer bits == 00
            if (header[0] == 0xFF && (header[1] & 0xF6) == 0xF0)
            {
                return "audio/aac";
            }

            // ASF / WMA header object GUID
            if (read >= 16 && header.SequenceEqual(AsfHeaderSignature))
            {
                return "audio/x-ms-wma";
            }

            return null;
        }
        finally
        {
            stream.Position = originalPosition;
        }
    }
}
