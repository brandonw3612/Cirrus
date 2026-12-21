// ReSharper disable InconsistentNaming

using System.Runtime.InteropServices;
using Microsoft.Win32;
using Velopack.Locators;

namespace Cirrus.Utilities;

/// <summary>
/// Registers an explicit Application User Model ID (AUMID), registry metadata, and Start Menu
/// shortcut for unpackaged execution so Windows Shell features such as SMTC resolve the app's
/// display name and icon instead of showing "Unknown App".
/// Uses direct COM vtable calls so Native AOT (<c>PublishAot</c>) works without runtime COM marshalling.
/// </summary>
internal static unsafe partial class AppIdentityRegistrar
{
    private const int ErrorSuccess = 0;
    private const int ErrorInsufficientBuffer = 122;
    private const uint ClsCtxInprocServer = 0x1;
    private const uint CoInitApartmentThreaded = 0x2;
    private const uint StgmRead = 0x0;
    private const uint SlgpRawPath = 0x4;
    private const ushort VtLpWstr = 31;
    private const uint ShcneCreate = 0x00000002;
    private const uint ShcneUpdateItem = 0x00002000;
    private const uint ShcnfPathW = 0x0005;
    private const int MaxPathBuffer = 1024;

    private static readonly Guid CLSID_ShellLink = new("00021401-0000-0000-C000-000000000046");
    private static readonly Guid IID_IShellLinkW = new("000214F9-0000-0000-C000-000000000046");
    private static readonly Guid IID_IPropertyStore = new("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
    private static readonly Guid IID_IPersistFile = new("0000010B-0000-0000-C000-000000000046");

    private static readonly PropertyKey PKEY_AppUserModel_ID = new()
    {
        FormatId = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
        PropertyId = 5
    };

    /// <summary>
    /// Sets the process-wide explicit AUMID before WinUI creates any windows.
    /// </summary>
    internal static void InitializeProcessIdentity()
    {
        if (IsPackaged()) return;

        try
        {
            _ = SetCurrentProcessExplicitAppUserModelID(AppEnvironment.AppUserModelId);
        }
        catch
        {
            // Never block application startup if AUMID assignment fails.
        }
    }

    /// <summary>
    /// Ensures the unpackaged AUMID is backed by registry metadata, and by a Start Menu shortcut
    /// stamped with <c>System.AppUserModel.ID</c> when running outside a Velopack installation.
    /// </summary>
    internal static void EnsureRegistered()
    {
        if (IsPackaged()) return;

        try
        {
            _ = SetCurrentProcessExplicitAppUserModelID(AppEnvironment.AppUserModelId);

            var processPath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath)) return;

            var normalizedProcessPath = Path.GetFullPath(processPath);
            var icoAssetPath = AppEnvironment.GetAssetPath("Assets", "ApplicationIcon.ico");
            var iconPath = File.Exists(icoAssetPath)
                ? Path.GetFullPath(icoAssetPath)
                : normalizedProcessPath;

            EnsureRegistryMetadata(AppEnvironment.AppUserModelId, AppEnvironment.ApplicationName, iconPath);

            // When installed via Velopack, Velopack's installer creates and maintains the Start Menu
            // shortcut with the matching --aumid value.
            if (!IsVelopackInstalled())
            {
                EnsureStartMenuShortcut(
                    AppEnvironment.AppUserModelId,
                    AppEnvironment.ApplicationName,
                    normalizedProcessPath,
                    AppEnvironment.AppDirectory,
                    iconPath);
            }
        }
        catch
        {
            // Keep startup resilient if registry or Start Menu access is restricted.
        }
    }

    /// <summary>
    /// Removes per-user AUMID registry metadata during Velopack uninstallation.
    /// </summary>
    internal static void Unregister()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(
                $@"Software\Classes\AppUserModelId\{AppEnvironment.AppUserModelId}",
                throwOnMissingSubKey: false);
        }
        catch
        {
            // Best-effort cleanup during uninstall.
        }
    }

    internal static bool IsPackaged()
    {
        uint length = 0;
        var result = GetCurrentPackageFullName(ref length, 0);
        return result is ErrorSuccess or ErrorInsufficientBuffer;
    }

    internal static bool IsVelopackInstalled() =>
        VelopackLocator.IsCurrentSet && VelopackLocator.Current.CurrentlyInstalledVersion is not null;

    private static void EnsureRegistryMetadata(string appUserModelId, string displayName, string iconPath)
    {
        var subKeyPath = $@"Software\Classes\AppUserModelId\{appUserModelId}";
        using var key = Registry.CurrentUser.CreateSubKey(subKeyPath);
        if (key is null) return;

        SetRegistryStringIfChanged(key, "DisplayName", displayName);
        SetRegistryStringIfChanged(key, "IconUri", iconPath);
        SetRegistryStringIfChanged(key, "IconBackgroundColor", "0");
    }

    private static void SetRegistryStringIfChanged(RegistryKey key, string name, string value)
    {
        if (key.GetValue(name) is string existing && string.Equals(existing, value, StringComparison.Ordinal))
        {
            return;
        }

        key.SetValue(name, value, RegistryValueKind.String);
    }

    private static void EnsureStartMenuShortcut(
        string appUserModelId,
        string displayName,
        string targetPath,
        string workingDirectory,
        string iconPath)
    {
        var programsDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        if (string.IsNullOrWhiteSpace(programsDir)) return;

        Directory.CreateDirectory(programsDir);
        var shortcutPath = Path.Join(programsDir, $"{displayName}.lnk");
        var existed = File.Exists(shortcutPath);

        var comHr = CoInitializeEx(0, CoInitApartmentThreaded);
        var shouldUninitialize = comHr >= 0;

        try
        {
            if (existed && ShortcutMatches(shortcutPath, appUserModelId, targetPath, iconPath))
            {
                return;
            }

            if (CreateOrUpdateShortcut(shortcutPath, appUserModelId, displayName, targetPath, workingDirectory, iconPath))
            {
                SHChangeNotify(existed ? ShcneUpdateItem : ShcneCreate, ShcnfPathW, shortcutPath, 0);
            }
        }
        finally
        {
            if (shouldUninitialize)
            {
                CoUninitialize();
            }
        }
    }

    private static bool ShortcutMatches(
        string shortcutPath,
        string expectedAppUserModelId,
        string expectedTargetPath,
        string expectedIconPath)
    {
        nint shellLink = 0;
        nint persistFile = 0;
        nint propertyStore = 0;

        try
        {
            if (CoCreateInstance(CLSID_ShellLink, 0, ClsCtxInprocServer, IID_IShellLinkW, out shellLink) < 0 ||
                shellLink == 0)
            {
                return false;
            }

            if (QueryInterface(shellLink, IID_IPersistFile, out persistFile) < 0 || persistFile == 0)
            {
                return false;
            }

            if (PersistFile_Load(persistFile, shortcutPath, StgmRead) < 0)
            {
                return false;
            }

            if (!TryGetShellLinkPath(shellLink, out var currentTarget) ||
                !PathsEqual(currentTarget, expectedTargetPath))
            {
                return false;
            }

            if (!TryGetShellLinkIconLocation(shellLink, out var currentIcon, out var currentIconIndex) ||
                currentIconIndex != 0 ||
                !PathsEqual(currentIcon, expectedIconPath))
            {
                return false;
            }

            if (QueryInterface(shellLink, IID_IPropertyStore, out propertyStore) < 0 || propertyStore == 0)
            {
                return false;
            }

            return TryGetPropertyString(propertyStore, PKEY_AppUserModel_ID, out var currentAumid) &&
                   string.Equals(currentAumid, expectedAppUserModelId, StringComparison.Ordinal);
        }
        finally
        {
            Release(propertyStore);
            Release(persistFile);
            Release(shellLink);
        }
    }

    private static bool CreateOrUpdateShortcut(
        string shortcutPath,
        string appUserModelId,
        string displayName,
        string targetPath,
        string workingDirectory,
        string iconPath)
    {
        nint shellLink = 0;
        nint propertyStore = 0;
        nint persistFile = 0;

        try
        {
            if (CoCreateInstance(CLSID_ShellLink, 0, ClsCtxInprocServer, IID_IShellLinkW, out shellLink) < 0 ||
                shellLink == 0)
            {
                return false;
            }

            if (ShellLink_SetPath(shellLink, targetPath) < 0) return false;
            if (ShellLink_SetWorkingDirectory(shellLink, workingDirectory) < 0) return false;
            if (ShellLink_SetDescription(shellLink, displayName) < 0) return false;
            if (ShellLink_SetIconLocation(shellLink, iconPath, 0) < 0) return false;

            if (QueryInterface(shellLink, IID_IPropertyStore, out propertyStore) < 0 || propertyStore == 0)
            {
                return false;
            }

            if (PropertyStore_SetStringValue(propertyStore, PKEY_AppUserModel_ID, appUserModelId) < 0) return false;
            if (PropertyStore_Commit(propertyStore) < 0) return false;

            if (QueryInterface(shellLink, IID_IPersistFile, out persistFile) < 0 || persistFile == 0)
            {
                return false;
            }

            return PersistFile_Save(persistFile, shortcutPath, remember: true) >= 0;
        }
        finally
        {
            Release(persistFile);
            Release(propertyStore);
            Release(shellLink);
        }
    }

    private static bool PathsEqual(string? left, string right)
    {
        if (string.IsNullOrWhiteSpace(left)) return false;

        try
        {
            return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static nint* GetVtable(nint comPtr) => *(nint**)comPtr;

    private static int QueryInterface(nint comPtr, in Guid riid, out nint ppv)
    {
        var guid = riid;
        nint result = 0;
        var fn = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)GetVtable(comPtr)[0];
        var hr = fn(comPtr, &guid, &result);
        ppv = result;
        return hr;
    }

    private static void Release(nint comPtr)
    {
        if (comPtr == 0) return;
        var fn = (delegate* unmanaged[Stdcall]<nint, uint>)GetVtable(comPtr)[2];
        _ = fn(comPtr);
    }

    private static bool TryGetShellLinkPath(nint shellLink, out string path)
    {
        var buffer = stackalloc char[MaxPathBuffer];
        buffer[0] = '\0';
        var fn = (delegate* unmanaged[Stdcall]<nint, char*, int, void*, uint, int>)GetVtable(shellLink)[3];
        var hr = fn(shellLink, buffer, MaxPathBuffer, null, SlgpRawPath);
        if (hr < 0)
        {
            path = string.Empty;
            return false;
        }

        path = new string(buffer);
        return true;
    }

    private static int ShellLink_SetDescription(nint shellLink, string description)
    {
        fixed (char* pDescription = description)
        {
            var fn = (delegate* unmanaged[Stdcall]<nint, char*, int>)GetVtable(shellLink)[7];
            return fn(shellLink, pDescription);
        }
    }

    private static int ShellLink_SetWorkingDirectory(nint shellLink, string workingDirectory)
    {
        fixed (char* pWorkingDirectory = workingDirectory)
        {
            var fn = (delegate* unmanaged[Stdcall]<nint, char*, int>)GetVtable(shellLink)[9];
            return fn(shellLink, pWorkingDirectory);
        }
    }

    private static bool TryGetShellLinkIconLocation(nint shellLink, out string iconPath, out int iconIndex)
    {
        var buffer = stackalloc char[MaxPathBuffer];
        buffer[0] = '\0';
        int index = 0;
        var fn = (delegate* unmanaged[Stdcall]<nint, char*, int, int*, int>)GetVtable(shellLink)[16];
        var hr = fn(shellLink, buffer, MaxPathBuffer, &index);
        if (hr < 0)
        {
            iconPath = string.Empty;
            iconIndex = 0;
            return false;
        }

        iconPath = new string(buffer);
        iconIndex = index;
        return true;
    }

    private static int ShellLink_SetIconLocation(nint shellLink, string iconPath, int iconIndex)
    {
        fixed (char* pIconPath = iconPath)
        {
            var fn = (delegate* unmanaged[Stdcall]<nint, char*, int, int>)GetVtable(shellLink)[17];
            return fn(shellLink, pIconPath, iconIndex);
        }
    }

    private static int ShellLink_SetPath(nint shellLink, string targetPath)
    {
        fixed (char* pTargetPath = targetPath)
        {
            var fn = (delegate* unmanaged[Stdcall]<nint, char*, int>)GetVtable(shellLink)[20];
            return fn(shellLink, pTargetPath);
        }
    }

    private static bool TryGetPropertyString(nint propertyStore, in PropertyKey key, out string value)
    {
        var propertyKey = key;
        PropVariant propVariant = default;
        try
        {
            var fn = (delegate* unmanaged[Stdcall]<nint, PropertyKey*, PropVariant*, int>)GetVtable(propertyStore)[5];
            var hr = fn(propertyStore, &propertyKey, &propVariant);
            if (hr < 0 || propVariant.vt != VtLpWstr || propVariant.pwszVal == 0)
            {
                value = string.Empty;
                return false;
            }

            value = Marshal.PtrToStringUni(propVariant.pwszVal) ?? string.Empty;
            return true;
        }
        finally
        {
            _ = PropVariantClear(ref propVariant);
        }
    }

    private static int PropertyStore_SetStringValue(nint propertyStore, in PropertyKey key, string value)
    {
        var propertyKey = key;
        fixed (char* pValue = value)
        {
            var propVariant = new PropVariant
            {
                vt = VtLpWstr,
                pwszVal = (nint)pValue
            };
            var fn = (delegate* unmanaged[Stdcall]<nint, PropertyKey*, PropVariant*, int>)GetVtable(propertyStore)[6];
            return fn(propertyStore, &propertyKey, &propVariant);
        }
    }

    private static int PropertyStore_Commit(nint propertyStore)
    {
        var fn = (delegate* unmanaged[Stdcall]<nint, int>)GetVtable(propertyStore)[7];
        return fn(propertyStore);
    }

    private static int PersistFile_Load(nint persistFile, string filePath, uint mode)
    {
        fixed (char* pFilePath = filePath)
        {
            var fn = (delegate* unmanaged[Stdcall]<nint, char*, uint, int>)GetVtable(persistFile)[5];
            return fn(persistFile, pFilePath, mode);
        }
    }

    private static int PersistFile_Save(nint persistFile, string filePath, bool remember)
    {
        fixed (char* pFilePath = filePath)
        {
            var fn = (delegate* unmanaged[Stdcall]<nint, char*, int, int>)GetVtable(persistFile)[6];
            return fn(persistFile, pFilePath, remember ? 1 : 0);
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial int GetCurrentPackageFullName(ref uint packageFullNameLength, nint packageFullName);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SetCurrentProcessExplicitAppUserModelID(string appId);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial void SHChangeNotify(uint wEventId, uint uFlags, string? dwItem1, nint dwItem2);

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint pvReserved, uint dwCoInit);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(
        in Guid rclsid,
        nint pUnkOuter,
        uint dwClsContext,
        in Guid riid,
        out nint ppv);

    [LibraryImport("ole32.dll")]
    private static partial int PropVariantClear(ref PropVariant pvar);

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid FormatId;
        public uint PropertyId;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(2)] public ushort wReserved1;
        [FieldOffset(4)] public ushort wReserved2;
        [FieldOffset(6)] public ushort wReserved3;
        [FieldOffset(8)] public nint pwszVal;
    }
}
