namespace FirmwareKit.CPIO.Extraction;

/// <summary>
/// Controls how extraction handles absolute entry paths.
/// </summary>
public enum AbsolutePathPolicy
{
    /// <summary>
    /// Reject absolute paths and throw.
    /// </summary>
    Reject = 0,

    /// <summary>
    /// Strip drive/root prefix and extract relative to destination.
    /// Closest behavior to GNU cpio --no-absolute-filenames.
    /// </summary>
    StripRoot,
}