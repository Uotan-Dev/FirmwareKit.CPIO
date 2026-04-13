namespace FirmwareKit.CPIO.Model;

/// <summary>
/// Supported archive formats aligned with GNU cpio naming.
/// </summary>
public enum ArchiveFormat
{
    Unknown = 0,
    Binary,
    OldAscii,
    NewAscii,
    CrcAscii,
    Tar,
    Ustar,
    HpOldAscii,
    HpBinary,
}
