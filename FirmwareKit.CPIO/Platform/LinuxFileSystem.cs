using System.ComponentModel;
using System.Runtime.InteropServices;

namespace FirmwareKit.CPIO.Platform;

internal sealed partial class LinuxFileSystem : IPlatformFileSystem
{
    public PlatformCapabilities Capabilities { get; } = new()
    {
        SupportsHardLinks = true,
        SupportsSpecialFiles = true,
        SupportsUnixPermissions = true,
        SupportsUnixOwnership = true,
        SupportsExtendedAttributes = true,
    };

    private const int S_IFIFO = 0x1000;
    private const int S_IFCHR = 0x2000;
    private const int S_IFBLK = 0x6000;

    public bool TryCreateHardLink(string linkPath, string targetPath, out string? error)
    {
        if (link(targetPath, linkPath) == 0)
        {
            error = null;
            return true;
        }

        error = GetLastErrorMessage();
        return false;
    }

    public bool TryCreateFifo(string path, int unixPermissions, out string? error)
    {
        if (mkfifo(path, unixPermissions & 0x0FFF) == 0)
        {
            error = null;
            return true;
        }

        error = GetLastErrorMessage();
        return false;
    }

    public bool TryCreateCharacterDevice(string path, int unixPermissions, uint major, uint minor, out string? error)
    {
        var dev = ComposeDeviceNumber(major, minor);
        if (mknod(path, S_IFCHR | (unixPermissions & 0x0FFF), dev) == 0)
        {
            error = null;
            return true;
        }

        error = GetLastErrorMessage();
        return false;
    }

    public bool TryCreateBlockDevice(string path, int unixPermissions, uint major, uint minor, out string? error)
    {
        var dev = ComposeDeviceNumber(major, minor);
        if (mknod(path, S_IFBLK | (unixPermissions & 0x0FFF), dev) == 0)
        {
            error = null;
            return true;
        }

        error = GetLastErrorMessage();
        return false;
    }

    public bool TrySetPermissions(string path, int unixPermissions, bool followSymlink, out string? error)
    {
        if (!followSymlink)
        {
            // Linux generally does not support setting symlink mode in a useful way.
            error = "Setting symlink permissions is not supported on Linux.";
            return false;
        }

        if (chmod(path, unixPermissions & 0x0FFF) == 0)
        {
            error = null;
            return true;
        }

        error = GetLastErrorMessage();
        return false;
    }

    public bool TrySetOwnership(string path, uint uid, uint gid, bool followSymlink, out string? error)
    {
        var rc = followSymlink
            ? chown(path, uid, gid)
            : lchown(path, uid, gid);

        if (rc == 0)
        {
            error = null;
            return true;
        }

        error = GetLastErrorMessage();
        return false;
    }

    public bool TrySetExtendedAttribute(string path, string name, byte[] value, bool followSymlink, out string? error)
    {
        var rc = followSymlink
            ? setxattr(path, name, value, (nuint)value.Length, 0)
            : lsetxattr(path, name, value, (nuint)value.Length, 0);

        if (rc == 0)
        {
            error = null;
            return true;
        }

        error = GetLastErrorMessage();
        return false;
    }

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int link(
        string oldpath,
        string newpath);

    [DllImport("libc", EntryPoint = "mkfifo", SetLastError = true)]
    private static extern int mkfifo(string path, int mode);

    [DllImport("libc", EntryPoint = "mknod", SetLastError = true)]
    private static extern int mknod(string path, int mode, ulong dev);

    [DllImport("libc", EntryPoint = "chmod", SetLastError = true)]
    private static extern int chmod(string path, int mode);

    [DllImport("libc", EntryPoint = "chown", SetLastError = true)]
    private static extern int chown(string path, uint owner, uint group);

    [DllImport("libc", EntryPoint = "lchown", SetLastError = true)]
    private static extern int lchown(string path, uint owner, uint group);

    [DllImport("libc", EntryPoint = "setxattr", SetLastError = true)]
    private static extern int setxattr(
        string path,
        string name,
        byte[] value,
        nuint size,
        int flags);

    [DllImport("libc", EntryPoint = "lsetxattr", SetLastError = true)]
    private static extern int lsetxattr(
        string path,
        string name,
        byte[] value,
        nuint size,
        int flags);

    private static string GetLastErrorMessage()
    {
        return new Win32Exception(Marshal.GetLastWin32Error()).Message;
    }

    private static ulong ComposeDeviceNumber(uint major, uint minor)
    {
        // Compatible with common Linux gnu_dev_makedev layout for small values.
        return ((ulong)(major & 0xFFF) << 8)
            | (minor & 0xFF)
            | ((ulong)(minor & ~0xFFU) << 12)
            | ((ulong)(major & ~0xFFFU) << 32);
    }
}
