namespace FirmwareKit.CPIO.Model;

/// <summary>
/// Lightweight archive entry metadata for listing and verification scenarios.
/// </summary>
public sealed class ArchiveEntrySummary
{
    /// <summary>
    /// Gets the normalized entry path within the archive.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the link target path for symbolic and hard-link entries.
    /// </summary>
    public string? LinkName { get; init; }

    /// <summary>
    /// Gets entry metadata such as file type, permissions, ownership, and timestamps.
    /// </summary>
    public required ArchiveEntryMetadata Metadata { get; init; }

    /// <summary>
    /// Gets the payload size in bytes.
    /// </summary>
    public long DataLength { get; init; }
}