namespace FirmwareKit.CPIO.Model;

/// <summary>
/// Supported archive formats aligned with GNU cpio naming.
/// </summary>
public enum ArchiveFormat
{
    /// <summary>
    /// Unknown or undetected archive format.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Legacy binary cpio format.
    /// </summary>
    Binary,

    /// <summary>
    /// Portable old ASCII cpio format (odc).
    /// </summary>
    OldAscii,

    /// <summary>
    /// New ASCII cpio format (newc).
    /// </summary>
    NewAscii,

    /// <summary>
    /// New ASCII cpio format with CRC checksum (crc).
    /// </summary>
    CrcAscii,

    /// <summary>
    /// Tar archive format with PAX support.
    /// </summary>
    Tar,

    /// <summary>
    /// USTAR tar format.
    /// </summary>
    Ustar,

    /// <summary>
    /// HP-UX old ASCII cpio variant.
    /// </summary>
    HpOldAscii,

    /// <summary>
    /// HP-UX binary cpio variant.
    /// </summary>
    HpBinary,
}
