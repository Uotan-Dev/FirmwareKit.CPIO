namespace FirmwareKit.CPIO.Extraction;

/// <summary>
/// Options for archive extraction behavior.
/// </summary>
public sealed class ExtractOptions
{
    /// <summary>
    /// Overwrites existing destination files when true.
    /// </summary>
    public bool Overwrite { get; init; } = true;

    /// <summary>
    /// Create missing parent directories for extracted files.
    /// When false, extraction fails if a parent directory does not already exist.
    /// </summary>
    public bool MakeDirectories { get; init; } = true;

    /// <summary>
    /// Policy for absolute archive entry paths.
    /// Default strips absolute prefixes and extracts relative to destination.
    /// </summary>
    public AbsolutePathPolicy AbsolutePathPolicy { get; init; } = AbsolutePathPolicy.StripRoot;

    /// <summary>
    /// Optional byte/halfword swapping for extracted regular file payloads.
    /// </summary>
    public DataSwapMode DataSwapMode { get; init; } = DataSwapMode.None;

    /// <summary>
    /// Restores last modification timestamps on extracted file system nodes.
    /// </summary>
    public bool RestoreModificationTime { get; init; } = true;

    /// <summary>
    /// Best-effort restoration of Unix permission bits.
    /// Non-Unix platforms may ignore this option.
    /// </summary>
    public bool RestorePermissions { get; init; } = true;

    /// <summary>
    /// Best-effort restoration of Unix owner/group metadata.
    /// This may require elevated privileges and can be ignored by platform implementations.
    /// </summary>
    public bool RestoreOwnership { get; init; }

    /// <summary>
    /// Best-effort restoration of extended attributes (xattr).
    /// </summary>
    public bool RestoreExtendedAttributes { get; init; } = true;

    /// <summary>
    /// Best-effort restoration for FIFO/character/block special files.
    /// </summary>
    public bool RestoreSpecialFiles { get; init; } = true;

    /// <summary>
    /// When a platform cannot create a special file, fallback to a regular empty file.
    /// </summary>
    public bool FallbackToRegularFileForUnsupportedSpecialFiles { get; init; } = true;

    /// <summary>
    /// Include only entries matching at least one wildcard pattern (for example: *.txt, dir/*).
    /// When empty, all entries are included.
    /// </summary>
    public IReadOnlyList<string> IncludePatterns { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Optional pattern file path, one pattern per line.
    /// </summary>
    public string? PatternFilePath { get; init; }

    /// <summary>
    /// Inverts include-pattern selection (GNU --nonmatching style).
    /// </summary>
    public bool NonMatching { get; init; }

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
    /// When true, throws when requested metadata/special-file operations are unsupported
    /// on the current platform instead of silently degrading.
    /// </summary>
    public bool StrictPlatformCompatibility { get; init; }

    /// <summary>
    /// Resolves hardlinks by inode only, ignoring device numbers.
    /// </summary>
    public bool DeviceIndependentHardlinks { get; init; }
}
