namespace FirmwareKit.CPIO.Writing;

/// <summary>
/// Options for archive serialization.
/// </summary>
public sealed class WriteOptions
{
    /// <summary>
    /// When true, auto-adds the TRAILER!!! end marker for cpio family formats.
    /// </summary>
    public bool IncludeTrailer { get; init; } = true;

    /// <summary>
    /// When true, symbolic links are emitted as link payload in cpio formats.
    /// </summary>
    public bool CpioSymlinkAsDataPayload { get; init; } = true;

    /// <summary>
    /// Include only entries matching at least one wildcard pattern (for example: *.txt, dir/*).
    /// When empty, all entries are included.
    /// </summary>
    public IReadOnlyList<string> IncludePatterns { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Exclude entries matching wildcard patterns. Applied after IncludePatterns.
    /// </summary>
    public IReadOnlyList<string> ExcludePatterns { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Optional exact-path rename map applied before include/exclude checks.
    /// Keys and values use archive-style relative paths.
    /// </summary>
    public IReadOnlyDictionary<string, string> RenameMap { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Renumber non-zero inode values in output to stable sequential values.
    /// </summary>
    public bool RenumberInodes { get; init; }

    /// <summary>
    /// Zero device numbers in output for reproducible archives.
    /// </summary>
    public bool IgnoreDeviceNumbers { get; init; }

    /// <summary>
    /// Optional owner override written to archive entries.
    /// </summary>
    public uint? OwnerUserId { get; init; }

    /// <summary>
    /// Optional group override written to archive entries.
    /// </summary>
    public uint? OwnerGroupId { get; init; }

    /// <summary>
    /// When true and the destination stream is seekable/readable, existing entries are read,
    /// merged with the new entries, and the archive is rewritten so the result behaves like append.
    /// </summary>
    public bool AppendExistingArchive { get; init; }
}
