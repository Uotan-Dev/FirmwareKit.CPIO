using System.ComponentModel;
using System.Runtime.InteropServices;

namespace FirmwareKit.CPIO.Platform;

internal sealed partial class WindowsFileSystem : IPlatformFileSystem
{
    public PlatformCapabilities Capabilities { get; } = new()
    {
        SupportsHardLinks = true,
        SupportsSpecialFiles = false,
        SupportsUnixPermissions = false,
        SupportsUnixOwnership = false,
        SupportsExtendedAttributes = false,
    };

    public bool TryCreateHardLink(string linkPath, string targetPath, out string? error)
    {
        if (CreateHardLinkW(linkPath, targetPath, IntPtr.Zero))
        {
            error = null;
            return true;
        }

        error = GetLastErrorMessage();
        return false;
    }

    public bool TryCreateFifo(string path, int unixPermissions, out string? error)
    {
        error = "FIFO creation is not supported on Windows in this library.";
        return false;
    }

    public bool TryCreateCharacterDevice(string path, int unixPermissions, uint major, uint minor, out string? error)
    {
        error = "Character device creation is not supported on Windows in this library.";
        return false;
    }

    public bool TryCreateBlockDevice(string path, int unixPermissions, uint major, uint minor, out string? error)
    {
        error = "Block device creation is not supported on Windows in this library.";
        return false;
    }

    public bool TrySetPermissions(string path, int unixPermissions, bool followSymlink, out string? error)
    {
        error = "Unix permission restoration is not supported on Windows.";
        return false;
    }

    public bool TrySetOwnership(string path, uint uid, uint gid, bool followSymlink, out string? error)
    {
        error = "Unix ownership restoration is not supported on Windows.";
        return false;
    }

    public bool TrySetExtendedAttribute(string path, string name, byte[] value, bool followSymlink, out string? error)
    {
        error = "xattr restoration is not supported on Windows.";
        return false;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

    private static string GetLastErrorMessage()
    {
        return new Win32Exception(Marshal.GetLastWin32Error()).Message;
    }
}
