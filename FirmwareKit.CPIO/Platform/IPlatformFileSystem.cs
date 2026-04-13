namespace FirmwareKit.CPIO.Platform;

/// <summary>
/// Platform abstraction for filesystem operations that may require OS-specific behavior.
/// </summary>
public interface IPlatformFileSystem
{
    /// <summary>
    /// Gets supported platform capabilities.
    /// </summary>
    PlatformCapabilities Capabilities { get; }

    /// <summary>
    /// Tries to create a hard link.
    /// </summary>
    /// <param name="linkPath">Path of the link to create.</param>
    /// <param name="targetPath">Existing target path for the link.</param>
    /// <param name="error">Error details when the operation fails.</param>
    /// <returns><see langword="true"/> when the operation succeeds; otherwise <see langword="false"/>.</returns>
    bool TryCreateHardLink(string linkPath, string targetPath, out string? error);

    /// <summary>
    /// Tries to create a FIFO special file.
    /// </summary>
    /// <param name="path">Destination path.</param>
    /// <param name="unixPermissions">Unix permissions for the created node.</param>
    /// <param name="error">Error details when the operation fails.</param>
    /// <returns><see langword="true"/> when the operation succeeds; otherwise <see langword="false"/>.</returns>
    bool TryCreateFifo(string path, int unixPermissions, out string? error);

    /// <summary>
    /// Tries to create a character device special file.
    /// </summary>
    /// <param name="path">Destination path.</param>
    /// <param name="unixPermissions">Unix permissions for the created node.</param>
    /// <param name="major">Major device number.</param>
    /// <param name="minor">Minor device number.</param>
    /// <param name="error">Error details when the operation fails.</param>
    /// <returns><see langword="true"/> when the operation succeeds; otherwise <see langword="false"/>.</returns>
    bool TryCreateCharacterDevice(string path, int unixPermissions, uint major, uint minor, out string? error);

    /// <summary>
    /// Tries to create a block device special file.
    /// </summary>
    /// <param name="path">Destination path.</param>
    /// <param name="unixPermissions">Unix permissions for the created node.</param>
    /// <param name="major">Major device number.</param>
    /// <param name="minor">Minor device number.</param>
    /// <param name="error">Error details when the operation fails.</param>
    /// <returns><see langword="true"/> when the operation succeeds; otherwise <see langword="false"/>.</returns>
    bool TryCreateBlockDevice(string path, int unixPermissions, uint major, uint minor, out string? error);

    /// <summary>
    /// Tries to set Unix permissions on a path.
    /// </summary>
    /// <param name="path">Target path.</param>
    /// <param name="unixPermissions">Unix permission bits.</param>
    /// <param name="followSymlink">Whether to follow symbolic links.</param>
    /// <param name="error">Error details when the operation fails.</param>
    /// <returns><see langword="true"/> when the operation succeeds; otherwise <see langword="false"/>.</returns>
    bool TrySetPermissions(string path, int unixPermissions, bool followSymlink, out string? error);

    /// <summary>
    /// Tries to set ownership on a path.
    /// </summary>
    /// <param name="path">Target path.</param>
    /// <param name="uid">Unix user ID.</param>
    /// <param name="gid">Unix group ID.</param>
    /// <param name="followSymlink">Whether to follow symbolic links.</param>
    /// <param name="error">Error details when the operation fails.</param>
    /// <returns><see langword="true"/> when the operation succeeds; otherwise <see langword="false"/>.</returns>
    bool TrySetOwnership(string path, uint uid, uint gid, bool followSymlink, out string? error);

    /// <summary>
    /// Tries to set an extended attribute on a path.
    /// </summary>
    /// <param name="path">Target path.</param>
    /// <param name="name">Attribute name.</param>
    /// <param name="value">Attribute value bytes.</param>
    /// <param name="followSymlink">Whether to follow symbolic links.</param>
    /// <param name="error">Error details when the operation fails.</param>
    /// <returns><see langword="true"/> when the operation succeeds; otherwise <see langword="false"/>.</returns>
    bool TrySetExtendedAttribute(string path, string name, byte[] value, bool followSymlink, out string? error);
}
