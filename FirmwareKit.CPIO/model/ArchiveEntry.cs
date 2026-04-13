namespace FirmwareKit.CPIO.Model;

/// <summary>
/// Represents one entry in an archive with metadata and content bytes.
/// </summary>
public sealed class ArchiveEntry
{
    public required string Name { get; init; }

    public string? LinkName { get; init; }

    public required ArchiveEntryMetadata Metadata { get; init; }

    public required byte[] Data { get; init; }
}
