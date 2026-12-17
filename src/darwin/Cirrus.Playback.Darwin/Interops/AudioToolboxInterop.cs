using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Cirrus.Playback.Darwin.Interops;

/// <summary>
/// NativeAOT-compatible P/Invoke declarations for macOS AudioToolbox (<c>AudioFile</c> and <c>ExtAudioFile</c>).
/// </summary>
internal static unsafe partial class AudioToolboxInterop
{
    private const string AudioToolboxLibrary = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";

    // OSStatus error codes
    internal const int NoErr = 0;
    internal const int AudioFileEndOfFileError = -39;
    internal const int AudioFilePositionError = -40;
    internal const int ParamErr = -50;
    internal const int IoErr = -36;

    // AudioFileTypeID FourCC values
    internal const uint AudioFileAIFFType = 0x41494646;    // 'AIFF'
    internal const uint AudioFileAIFCType = 0x41494643;    // 'AIFC'
    internal const uint AudioFileAACADTSType = 0x61647473; // 'adts'
    internal const uint AudioFileMPEG4Type = 0x6D703466;   // 'mp4f'
    internal const uint AudioFileM4AType = 0x6D346166;     // 'm4af'
    internal const uint AudioFileCAFType = 0x63616666;     // 'caff'

    // ExtAudioFilePropertyID FourCC values
    internal const uint ExtAudioFilePropertyFileDataFormat = 0x66666D74;   // 'ffmt'
    internal const uint ExtAudioFilePropertyClientDataFormat = 0x63666D74; // 'cfmt'
    internal const uint ExtAudioFilePropertyFileLengthFrames = 0x2366726D; // '#frm'

    // AudioFormatID & AudioFormatFlags
    internal const uint AudioFormatLinearPCM = 0x6C70636D; // 'lpcm'
    internal const uint AudioFormatFlagIsFloat = 1u << 0;
    internal const uint AudioFormatFlagIsPacked = 1u << 3;
    internal const uint AudioFormatFlagsNativeFloatPacked = AudioFormatFlagIsFloat | AudioFormatFlagIsPacked;

    [StructLayout(LayoutKind.Sequential)]
    internal struct AudioStreamBasicDescription
    {
        public double SampleRate;
        public uint FormatID;
        public uint FormatFlags;
        public uint BytesPerPacket;
        public uint FramesPerPacket;
        public uint BytesPerFrame;
        public uint ChannelsPerFrame;
        public uint BitsPerChannel;
        public uint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AudioBuffer
    {
        public uint NumberChannels;
        public uint DataByteSize;
        public void* Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AudioBufferList
    {
        public uint NumberBuffers;
        public AudioBuffer Buffer0;
    }

    [LibraryImport(AudioToolboxLibrary)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int AudioFileOpenWithCallbacks(
        void* inClientData,
        delegate* unmanaged[Cdecl]<void*, long, uint, void*, uint*, int> inReadFunc,
        void* inWriteFunc,
        delegate* unmanaged[Cdecl]<void*, long> inGetSizeFunc,
        void* inSetSizeFunc,
        uint inFileTypeHint,
        out nint outAudioFile);

    [LibraryImport(AudioToolboxLibrary)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int AudioFileClose(nint inAudioFile);

    [LibraryImport(AudioToolboxLibrary)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int ExtAudioFileWrapAudioFileID(
        nint inFileID,
        byte inForWriting,
        out nint outExtAudioFile);

    [LibraryImport(AudioToolboxLibrary)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int ExtAudioFileDispose(nint inExtAudioFile);

    [LibraryImport(AudioToolboxLibrary)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int ExtAudioFileGetProperty(
        nint inExtAudioFile,
        uint inPropertyID,
        ref uint ioPropertyDataSize,
        void* outPropertyData);

    [LibraryImport(AudioToolboxLibrary)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int ExtAudioFileSetProperty(
        nint inExtAudioFile,
        uint inPropertyID,
        uint inPropertyDataSize,
        void* inPropertyData);

    [LibraryImport(AudioToolboxLibrary)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int ExtAudioFileRead(
        nint inExtAudioFile,
        ref uint ioNumberFrames,
        ref AudioBufferList ioData);

    [LibraryImport(AudioToolboxLibrary)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int ExtAudioFileSeek(
        nint inExtAudioFile,
        long inFrameOffset);
}
