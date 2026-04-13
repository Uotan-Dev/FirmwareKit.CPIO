namespace FirmwareKit.CPIO.Platform;

/// <summary>
/// Describes filesystem capabilities available on the current platform implementation.
/// </summary>
public sealed class PlatformCapabilities
{
    /// <summary>
    /// Gets whether hard-link creation is supported.
    /// </summary>
    public required bool SupportsHardLinks { get; init; }

    /// <summary>
    /// Gets whether FIFO and device node creation is supported.
    /// </summary>
    public required bool SupportsSpecialFiles { get; init; }

    /// <summary>
    /// Gets whether Unix permission changes are supported.
    /// </summary>
    public required bool SupportsUnixPermissions { get; init; }

    /// <summary>
    /// Gets whether Unix ownership changes are supported.
    /// </summary>
    public required bool SupportsUnixOwnership { get; init; }

    /// <summary>
    /// Gets whether extended attribute operations are supported.
    /// </summary>
    public required bool SupportsExtendedAttributes { get; init; }
}
