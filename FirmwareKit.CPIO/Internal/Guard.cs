namespace FirmwareKit.CPIO.Internal;

internal static class Guard
{
    public static void ThrowIfNull(object? value)
    {
        if (value is null)
        {
            throw new ArgumentNullException();
        }
    }
}
