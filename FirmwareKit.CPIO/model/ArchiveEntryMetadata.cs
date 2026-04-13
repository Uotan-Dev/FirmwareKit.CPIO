namespace FirmwareKit.CPIO.Model;

/// <summary>
/// Unified metadata abstraction for CPIO/TAR entries.
/// </summary>
public sealed class ArchiveEntryMetadata
{
    /// <summary>
    /// Gets the inode number when available.
    /// </summary>
    public ulong Inode { get; init; }

    /// <summary>
    /// Gets the raw mode value stored by the archive format.
    /// </summary>
    public uint Mode { get; init; }

    /// <summary>
    /// Gets the user ID associated with the entry.
    /// </summary>
    public uint UserId { get; init; }

    /// <summary>
    /// Gets the group ID associated with the entry.
    /// </summary>
    public uint GroupId { get; init; }

    /// <summary>
    /// Gets the major device number for the containing device.
    /// </summary>
    public uint DeviceMajor { get; init; }

    /// <summary>
    /// Gets the minor device number for the containing device.
    /// </summary>
    public uint DeviceMinor { get; init; }

    /// <summary>
    /// Gets the major device number for special file targets.
    /// </summary>
    public uint RDeviceMajor { get; init; }

    /// <summary>
    /// Gets the minor device number for special file targets.
    /// </summary>
    public uint RDeviceMinor { get; init; }

    /// <summary>
    /// Gets the hard-link count reported by metadata.
    /// </summary>
    public ulong LinkCount { get; init; }

    /// <summary>
    /// Gets the Unix timestamp (seconds) for last modification time.
    /// </summary>
    public long ModificationTimeUnixSeconds { get; init; }

    /// <summary>
    /// Gets the checksum value for formats that carry checksums.
    /// </summary>
    public uint Checksum { get; init; }

    /// <summary>
    /// Gets the normalized file type.
    /// </summary>
    public CpioFileType FileType { get; init; }

    /// <summary>
    /// Gets Unix permission bits.
    /// </summary>
    public int UnixPermissions { get; init; }

    /// <summary>
    /// Optional extended attributes keyed by xattr name.
    /// Value is raw bytes for platform-specific attribute payload.
    /// </summary>
    public IReadOnlyDictionary<string, byte[]> ExtendedAttributes { get; init; } = new Dictionary<string, byte[]>();
}
