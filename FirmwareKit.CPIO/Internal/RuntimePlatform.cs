using System.Runtime.InteropServices;

namespace FirmwareKit.CPIO.Internal;

internal static class RuntimePlatform
{
    public static bool IsWindows()
    {
        return RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    }

    public static bool IsMacOS()
    {
        return RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
    }
}
