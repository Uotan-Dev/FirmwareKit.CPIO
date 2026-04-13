namespace FirmwareKit.CPIO.Model;

/// <summary>
/// CPIO/POSIX file type bits.
/// </summary>
public enum CpioFileType
{
    Unknown = 0,
    Regular,
    Directory,
    SymbolicLink,
    HardLink,
    CharacterDevice,
    BlockDevice,
    Fifo,
    Socket,
}
