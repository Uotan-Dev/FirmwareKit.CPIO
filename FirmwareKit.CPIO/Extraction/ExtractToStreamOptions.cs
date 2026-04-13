namespace FirmwareKit.CPIO.Extraction;

/// <summary>
/// Controls behavior for stream extraction workflows similar to GNU --to-stdout.
/// </summary>
public sealed class ExtractToStreamOptions
{
    /// <summary>
    /// Include patterns used to select entries for output.
    /// </summary>
    public IReadOnlyList<string> Patterns { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Optional path to a pattern file containing one pattern per line.
    /// </summary>
    public string? PatternFilePath { get; init; }

    /// <summary>
    /// Inverts pattern selection so non-matching entries are emitted.
    /// </summary>
    public bool NonMatching { get; init; }

    /// <summary>
    /// Writes file names to ProgressWriter when entries are processed.
    /// </summary>
    public bool Verbose { get; init; }

    /// <summary>
    /// Writes '.' to ProgressWriter per processed entry.
    /// </summary>
    public bool Dot { get; init; }

    /// <summary>
    /// Writes numeric uid/gid in verbose lines.
    /// </summary>
    public bool NumericUidGid { get; init; } = true;

    /// <summary>
    /// Optional writer used for progress output.
    /// </summary>
    public TextWriter? ProgressWriter { get; init; }
}