namespace FirmwareKit.CPIO.Platform;

public sealed class PlatformCapabilities
{
    public required bool SupportsHardLinks { get; init; }

    public required bool SupportsSpecialFiles { get; init; }

    public required bool SupportsUnixPermissions { get; init; }

    public required bool SupportsUnixOwnership { get; init; }

    public required bool SupportsExtendedAttributes { get; init; }
}
