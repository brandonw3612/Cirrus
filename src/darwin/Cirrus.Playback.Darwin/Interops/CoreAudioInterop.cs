using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Cirrus.Playback.Darwin.Interops;

/// <summary>
/// NativeAOT-compatible P/Invoke declarations for macOS CoreAudio HAL property listeners.
/// </summary>
internal static unsafe partial class CoreAudioInterop
{
    private const string CoreAudioLibrary = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio";

    internal const uint AudioObjectSystemObject = 1;
    internal const uint AudioHardwarePropertyDefaultOutputDevice = 0x644F7574; // 'dOut'
    internal const uint AudioObjectPropertyScopeGlobal = 0x676C6F62;           // 'glob'
    internal const uint AudioObjectPropertyElementMain = 0;

    [StructLayout(LayoutKind.Sequential)]
    internal struct AudioObjectPropertyAddress
    {
        public uint Selector;
        public uint Scope;
        public uint Element;
    }

    [LibraryImport(CoreAudioLibrary)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int AudioObjectAddPropertyListener(
        uint inObjectID,
        in AudioObjectPropertyAddress inAddress,
        delegate* unmanaged[Cdecl]<uint, uint, AudioObjectPropertyAddress*, void*, int> inListener,
        void* inClientData);

    [LibraryImport(CoreAudioLibrary)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int AudioObjectRemovePropertyListener(
        uint inObjectID,
        in AudioObjectPropertyAddress inAddress,
        delegate* unmanaged[Cdecl]<uint, uint, AudioObjectPropertyAddress*, void*, int> inListener,
        void* inClientData);
}
