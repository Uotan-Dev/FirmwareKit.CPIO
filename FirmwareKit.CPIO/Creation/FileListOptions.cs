namespace FirmwareKit.CPIO.Creation;

/// <summary>
/// Options for creating archives from file list inputs.
/// </summary>
public sealed class FileListOptions
{
    /// <summary>
    /// Treat file list input as NUL-separated instead of newline-separated.
    /// </summary>
    public bool NullTerminatedInput { get; init; }

    /// <summary>
    /// Optional include/exclude patterns applied to file-list paths.
    /// </summary>
    public IReadOnlyList<string> Patterns { get; init; } = Array.Empty<string>();

    /// <summary>
    /// When true, select paths that do NOT match patterns.
    /// </summary>
    public bool NonMatching { get; init; }

    /// <summary>
    /// Optional path to pattern file, one pattern per line.
    /// </summary>
    public string? PatternFilePath { get; init; }

    /// <summary>
    /// Follow symlinks and archive pointed-to files instead of link entries.
    /// </summary>
    public bool DereferenceSymlinks { get; init; }
}