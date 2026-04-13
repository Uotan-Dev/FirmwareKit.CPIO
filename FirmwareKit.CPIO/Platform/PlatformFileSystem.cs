using FirmwareKit.CPIO.Internal;

namespace FirmwareKit.CPIO.Platform;

public static class PlatformFileSystem
{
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
