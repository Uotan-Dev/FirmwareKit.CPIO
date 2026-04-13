namespace FirmwareKit.CPIO.Platform;

public interface IPlatformFileSystem
{
    PlatformCapabilities Capabilities { get; }

    bool TryCreateHardLink(string linkPath, string targetPath, out string? error);

    bool TryCreateFifo(string path, int unixPermissions, out string? error);

    bool TryCreateCharacterDevice(string path, int unixPermissions, uint major, uint minor, out string? error);

    bool TryCreateBlockDevice(string path, int unixPermissions, uint major, uint minor, out string? error);

    bool TrySetPermissions(string path, int unixPermissions, bool followSymlink, out string? error);

    bool TrySetOwnership(string path, uint uid, uint gid, bool followSymlink, out string? error);

    bool TrySetExtendedAttribute(string path, string name, byte[] value, bool followSymlink, out string? error);
}
