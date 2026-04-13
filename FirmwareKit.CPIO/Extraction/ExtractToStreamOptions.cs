namespace FirmwareKit.CPIO.Extraction;

/// <summary>
/// Controls behavior for stream extraction workflows similar to GNU --to-stdout.
/// </summary>
public sealed class ExtractToStreamOptions
{
    public IReadOnlyList<string> Patterns { get; init; } = Array.Empty<string>();

    public string? PatternFilePath { get; init; }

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

    public TextWriter? ProgressWriter { get; init; }
}