using FirmwareKit.CPIO.Internal;

namespace FirmwareKit.CPIO.Platform;

/// <summary>
/// Resolves the platform-specific filesystem implementation for the current runtime.
/// </summary>
public static class PlatformFileSystem
{
    /// <summary>
    /// Creates a platform-specific filesystem implementation.
    /// </summary>
    /// <returns>An <see cref="IPlatformFileSystem"/> implementation for the current operating system.</returns>
    public static IPlatformFileSystem Create()
    {
        if (RuntimePlatform.IsWindows())
        {
            return new WindowsFileSystem();
        }

        if (RuntimePlatform.IsMacOS())
        {
            return new MacOsFileSystem();
        }

        return new LinuxFileSystem();
    }
}
