namespace FirmwareKit.CPIO.Model;

/// <summary>
/// Stream I/O options used by archive read/write operations.
/// </summary>
public sealed class ArchiveIoOptions
{
    /// <summary>
    /// Preferred I/O size in bytes. Defaults to 512 bytes.
    /// </summary>
    public int IoSizeBytes { get; init; } = 512;

    /// <summary>
    /// Optional block size in 512-byte units. If set, it overrides IoSizeBytes.
    /// </summary>
    public int? BlockSize512 { get; init; }

    /// <summary>
    /// When true, write operations pad final archive bytes to block boundary.
    /// </summary>
    public bool PadToBlockBoundary { get; init; }

    public int GetBufferSize()
    {
        var candidate = BlockSize512.HasValue
            ? checked(BlockSize512.Value * 512)
            : IoSizeBytes;

        return Math.Max(1, candidate);
    }
}