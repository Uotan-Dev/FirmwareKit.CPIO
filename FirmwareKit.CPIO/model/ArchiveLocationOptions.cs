namespace FirmwareKit.CPIO.Model;

/// <summary>
/// Controls how archive location strings are resolved.
/// </summary>
public sealed class ArchiveLocationOptions
{
    /// <summary>
    /// Treat host:path values as local paths.
    /// </summary>
    public bool ForceLocal { get; init; }

    /// <summary>
    /// Optional remote opener used when host:path is detected and ForceLocal is false.
    /// </summary>
    public Func<string, string, FileAccess, Stream>? OpenRemoteStream { get; init; }
}