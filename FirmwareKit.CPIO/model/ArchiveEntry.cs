namespace FirmwareKit.CPIO.Model;

/// <summary>
/// Represents one entry in an archive with metadata and content bytes.
/// </summary>
public sealed class ArchiveEntry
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
    /// Gets the raw payload bytes for the entry.
    /// </summary>
    public required byte[] Data { get; init; }
}
