namespace FirmwareKit.CPIO.Model;

/// <summary>
/// CPIO/POSIX file type bits.
/// </summary>
public enum CpioFileType
{
    /// <summary>
    /// Unknown or unspecified file type.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Regular file.
    /// </summary>
    Regular,

    /// <summary>
    /// Directory.
    /// </summary>
    Directory,

    /// <summary>
    /// Symbolic link.
    /// </summary>
    SymbolicLink,

    /// <summary>
    /// Hard link.
    /// </summary>
    HardLink,

    /// <summary>
    /// Character device node.
    /// </summary>
    CharacterDevice,

    /// <summary>
    /// Block device node.
    /// </summary>
    BlockDevice,

    /// <summary>
    /// FIFO special file.
    /// </summary>
    Fifo,

    /// <summary>
    /// Socket special file.
    /// </summary>
    Socket,
}
