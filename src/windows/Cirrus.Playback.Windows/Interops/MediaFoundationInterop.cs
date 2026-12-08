// ReSharper disable InconsistentNaming

using System.Runtime.InteropServices;

namespace Cirrus.Playback.Windows.Interops;

/// <summary>
/// Native AOT-compatible Windows Media Foundation P/Invoke and direct COM vtable bindings.
/// Avoids built-in <c>[ComImport]</c> runtime marshalling so <c>PublishAot</c> works cleanly.
/// </summary>
internal static unsafe partial class MediaFoundationInterop
{
    internal const uint MF_VERSION = 0x00020070;
    internal const uint MFSTARTUP_NOSOCKET = 1;

    internal const uint MF_SOURCE_READER_FIRST_AUDIO_STREAM = 0xFFFFFFFD;
    internal const uint MF_SOURCE_READER_ALL_STREAMS = 0xFFFFFFFE;
    internal const uint MF_SOURCE_READER_MEDIASOURCE = 0xFFFFFFFF;

    internal const uint MF_SOURCE_READERF_ENDOFSTREAM = 0x00000002;
    internal const uint MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED = 0x00000020;

    internal const ushort VT_I8 = 20;
    internal const ushort VT_UI8 = 21;

    internal static readonly Guid IID_IMFAttributes = new("2cd2d921-c447-44a7-a13c-4adabfc247e3");

    internal static readonly Guid MF_MT_MAJOR_TYPE = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    internal static readonly Guid MF_MT_SUBTYPE = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    internal static readonly Guid MFMediaType_Audio = new("73647561-0000-0010-8000-00aa00389b71");
    internal static readonly Guid MFAudioFormat_Float = new("00000003-0000-0010-8000-00aa00389b71");
    internal static readonly Guid MF_MT_AUDIO_NUM_CHANNELS = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");
    internal static readonly Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
    internal static readonly Guid MF_MT_AUDIO_BITS_PER_SAMPLE = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
    internal static readonly Guid MF_PD_DURATION = new("6c990d33-bb8e-477a-8598-0d5d96fcd88a");
    internal static readonly Guid MF_BYTESTREAM_CONTENT_TYPE = new("fc358289-3cb6-460c-a424-b6681260375a");

    private static int _mfInitialized;

    internal static void EnsureMediaFoundationStarted()
    {
        if (Volatile.Read(ref _mfInitialized) != 0) return;

        var hr = MFStartup(MF_VERSION, MFSTARTUP_NOSOCKET);
        if (hr >= 0)
        {
            Volatile.Write(ref _mfInitialized, 1);
        }
        else
        {
            Marshal.ThrowExceptionForHR(hr);
        }
    }

    [LibraryImport("mfplat.dll")]
    internal static partial int MFStartup(uint version, uint dwFlags);

    [LibraryImport("mfplat.dll")]
    internal static partial int MFCreateMediaType(out nint ppMFType);

    [LibraryImport("mfplat.dll")]
    internal static partial int MFCreateMFByteStreamOnStreamEx(nint punkStream, out nint ppByteStream);

    [LibraryImport("mfreadwrite.dll")]
    internal static partial int MFCreateSourceReaderFromByteStream(
        nint pByteStream,
        nint pAttributes,
        out nint ppSourceReader);

    [LibraryImport("ole32.dll")]
    internal static partial int PropVariantClear(ref PropVariant pvar);

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    internal struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(2)] public ushort wReserved1;
        [FieldOffset(4)] public ushort wReserved2;
        [FieldOffset(6)] public ushort wReserved3;
        [FieldOffset(8)] public long hVal;
        [FieldOffset(8)] public ulong uhVal;

        public static PropVariant FromInt64(long value) => new()
        {
            vt = VT_I8,
            hVal = value
        };
    }

    private static nint* GetVtable(nint comPtr) => *(nint**)comPtr;

    #region IUnknown

    internal static int QueryInterface(nint comPtr, in Guid riid, out nint ppv)
    {
        var guid = riid;
        nint result = 0;
        var fn = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)GetVtable(comPtr)[0];
        var hr = fn(comPtr, &guid, &result);
        ppv = result;
        return hr;
    }

    internal static uint Release(nint comPtr)
    {
        if (comPtr == 0) return 0;
        var fn = (delegate* unmanaged[Stdcall]<nint, uint>)GetVtable(comPtr)[2];
        return fn(comPtr);
    }

    #endregion

    #region IMFAttributes / IMFMediaType

    internal static int Attributes_GetUINT32(nint attrs, in Guid key, out uint value)
    {
        var k = key;
        uint v = 0;
        var fn = (delegate* unmanaged[Stdcall]<nint, Guid*, uint*, int>)GetVtable(attrs)[7];
        var hr = fn(attrs, &k, &v);
        value = v;
        return hr;
    }

    internal static int Attributes_SetUINT32(nint attrs, in Guid key, uint value)
    {
        var k = key;
        var fn = (delegate* unmanaged[Stdcall]<nint, Guid*, uint, int>)GetVtable(attrs)[21];
        return fn(attrs, &k, value);
    }

    internal static int Attributes_SetGUID(nint attrs, in Guid key, in Guid value)
    {
        var k = key;
        var v = value;
        var fn = (delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)GetVtable(attrs)[24];
        return fn(attrs, &k, &v);
    }

    internal static int Attributes_SetString(nint attrs, in Guid key, string value)
    {
        var k = key;
        fixed (char* pValue = value)
        {
            var fn = (delegate* unmanaged[Stdcall]<nint, Guid*, char*, int>)GetVtable(attrs)[25];
            return fn(attrs, &k, pValue);
        }
    }

    #endregion

    #region IMFSourceReader

    internal static int SourceReader_SetStreamSelection(nint reader, uint streamIndex, bool selected)
    {
        var fn = (delegate* unmanaged[Stdcall]<nint, uint, int, int>)GetVtable(reader)[4];
        return fn(reader, streamIndex, selected ? 1 : 0);
    }

    internal static int SourceReader_GetCurrentMediaType(nint reader, uint streamIndex, out nint mediaType)
    {
        nint mt = 0;
        var fn = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)GetVtable(reader)[6];
        var hr = fn(reader, streamIndex, &mt);
        mediaType = mt;
        return hr;
    }

    internal static int SourceReader_SetCurrentMediaType(nint reader, uint streamIndex, nint mediaType)
    {
        var fn = (delegate* unmanaged[Stdcall]<nint, uint, uint*, nint, int>)GetVtable(reader)[7];
        return fn(reader, streamIndex, null, mediaType);
    }

    internal static int SourceReader_SetCurrentPosition(nint reader, long position100ns)
    {
        var guidNull = Guid.Empty;
        var pv = PropVariant.FromInt64(position100ns);
        var fn = (delegate* unmanaged[Stdcall]<nint, Guid*, PropVariant*, int>)GetVtable(reader)[8];
        return fn(reader, &guidNull, &pv);
    }

    internal static int SourceReader_ReadSample(
        nint reader,
        uint streamIndex,
        uint controlFlags,
        out uint actualStreamIndex,
        out uint streamFlags,
        out long timestamp,
        out nint sample)
    {
        uint actual = 0;
        uint flags = 0;
        long ts = 0;
        nint s = 0;
        var fn = (delegate* unmanaged[Stdcall]<nint, uint, uint, uint*, uint*, long*, nint*, int>)GetVtable(reader)[9];
        var hr = fn(reader, streamIndex, controlFlags, &actual, &flags, &ts, &s);
        actualStreamIndex = actual;
        streamFlags = flags;
        timestamp = ts;
        sample = s;
        return hr;
    }

    internal static int SourceReader_Flush(nint reader, uint streamIndex)
    {
        var fn = (delegate* unmanaged[Stdcall]<nint, uint, int>)GetVtable(reader)[10];
        return fn(reader, streamIndex);
    }

    internal static int SourceReader_GetPresentationAttribute(
        nint reader,
        uint streamIndex,
        in Guid attribute,
        out PropVariant value)
    {
        var attr = attribute;
        PropVariant pv = default;
        var fn = (delegate* unmanaged[Stdcall]<nint, uint, Guid*, PropVariant*, int>)GetVtable(reader)[12];
        var hr = fn(reader, streamIndex, &attr, &pv);
        value = pv;
        return hr;
    }

    #endregion

    #region IMFSample

    internal static int Sample_ConvertToContiguousBuffer(nint sample, out nint buffer)
    {
        nint buf = 0;
        var fn = (delegate* unmanaged[Stdcall]<nint, nint*, int>)GetVtable(sample)[41];
        var hr = fn(sample, &buf);
        buffer = buf;
        return hr;
    }

    #endregion

    #region IMFMediaBuffer

    internal static int MediaBuffer_Lock(nint buffer, out byte* data, out uint maxLength, out uint currentLength)
    {
        byte* ptr = null;
        uint maxLen = 0;
        uint curLen = 0;
        var fn = (delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)GetVtable(buffer)[3];
        var hr = fn(buffer, &ptr, &maxLen, &curLen);
        data = ptr;
        maxLength = maxLen;
        currentLength = curLen;
        return hr;
    }

    internal static int MediaBuffer_Unlock(nint buffer)
    {
        var fn = (delegate* unmanaged[Stdcall]<nint, int>)GetVtable(buffer)[4];
        return fn(buffer);
    }

    #endregion
}
