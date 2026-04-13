using FirmwareKit.CPIO.Internal;
using FirmwareKit.CPIO.Model;
using FirmwareKit.CPIO.Platform;

namespace FirmwareKit.CPIO.Extraction;

/// <summary>
/// Extracts archive entries to a destination directory on the local filesystem.
/// </summary>
public sealed class CpioExtractor
{
    private readonly IPlatformFileSystem _platformFileSystem;

    /// <summary>
    /// Initializes a new instance of the <see cref="CpioExtractor"/> class.
    /// </summary>
    /// <param name="platformFileSystem">Optional platform filesystem abstraction. When null, a runtime-specific implementation is used.</param>
    public CpioExtractor(IPlatformFileSystem? platformFileSystem = null)
    {
        _platformFileSystem = platformFileSystem ?? PlatformFileSystem.Create();
    }

    /// <summary>
    /// Extracts archive entries to a destination directory.
    /// </summary>
    /// <param name="entries">Archive entries to extract.</param>
    /// <param name="destinationDirectory">Target directory path.</param>
    /// <param name="options">Optional extraction behavior options.</param>
    public void ExtractToDirectory(IEnumerable<ArchiveEntry> entries, string destinationDirectory, ExtractOptions? options = null)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(entries);
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(destinationDirectory);

        var opts = options ?? new ExtractOptions();
        Directory.CreateDirectory(destinationDirectory);
        var renameMap = NormalizeRenameMap(opts.RenameMap);
        var includePatterns = ResolveIncludePatterns(opts);
        ValidatePlatformCapabilities(opts);

        var inodeMap = new Dictionary<(ulong Inode, uint DevMajor, uint DevMinor), string>();
        foreach (var entry in entries)
        {
            var transformedEntry = TransformEntry(entry, renameMap);
            if (!ShouldInclude(transformedEntry.Name, includePatterns, opts.ExcludePatterns, opts.NonMatching))
            {
                continue;
            }

            var targetPath = BuildSafePath(destinationDirectory, transformedEntry.Name, opts);
            EnsureParentDirectory(targetPath, opts.MakeDirectories);

            switch (transformedEntry.Metadata.FileType)
            {
                case CpioFileType.Directory:
                    Directory.CreateDirectory(targetPath);
                    break;
                case CpioFileType.SymbolicLink:
                    ExtractSymbolicLink(transformedEntry, targetPath, opts);
                    break;
                case CpioFileType.HardLink:
                    ExtractHardLink(transformedEntry, targetPath, inodeMap, opts);
                    break;
                case CpioFileType.Fifo:
                case CpioFileType.CharacterDevice:
                case CpioFileType.BlockDevice:
                    ExtractSpecialFile(transformedEntry, targetPath, opts);
                    break;
                default:
                    ExtractRegularLikeFile(transformedEntry, targetPath, opts);
                    RegisterInodeMapping(transformedEntry, targetPath, inodeMap, opts.DeviceIndependentHardlinks);
                    break;
            }

            if (opts.RestoreModificationTime)
            {
                TryRestoreMtime(targetPath, transformedEntry.Metadata.ModificationTimeUnixSeconds);
            }

            ApplyMetadataBestEffort(targetPath, transformedEntry, opts);
        }
    }

    private void ExtractRegularLikeFile(ArchiveEntry entry, string targetPath, ExtractOptions options)
    {
        if (File.Exists(targetPath))
        {
            if (!options.Overwrite)
            {
                return;
            }

            File.Delete(targetPath);
        }

        var data = ApplyDataSwap(entry.Data, options.DataSwapMode);
        File.WriteAllBytes(targetPath, data);
    }

    private static byte[] ApplyDataSwap(byte[] input, DataSwapMode mode)
    {
        if (input.Length == 0 || mode == DataSwapMode.None)
        {
            return input;
        }

        var output = new byte[input.Length];
        Buffer.BlockCopy(input, 0, output, 0, input.Length);

        if (mode is DataSwapMode.SwapBytes or DataSwapMode.SwapBoth)
        {
            for (var i = 0; i + 1 < output.Length; i += 2)
            {
                (output[i], output[i + 1]) = (output[i + 1], output[i]);
            }
        }

        if (mode is DataSwapMode.SwapHalfwords or DataSwapMode.SwapBoth)
        {
            for (var i = 0; i + 3 < output.Length; i += 4)
            {
                (output[i], output[i + 2]) = (output[i + 2], output[i]);
                (output[i + 1], output[i + 3]) = (output[i + 3], output[i + 1]);
            }
        }

        return output;
    }

    private void ExtractSymbolicLink(ArchiveEntry entry, string targetPath, ExtractOptions options)
    {
        var linkTarget = entry.LinkName ?? System.Text.Encoding.UTF8.GetString(entry.Data);
        if (File.Exists(targetPath) || Directory.Exists(targetPath))
        {
            if (!options.Overwrite)
            {
                return;
            }

            TryDeleteFileSystemNode(targetPath);
        }

#if NET6_0_OR_GREATER
        File.CreateSymbolicLink(targetPath, linkTarget);
#else
        ThrowIfStrict(options, $"Creating symlink '{targetPath}' is not supported on this target framework.", null);
        ExtractRegularLikeFile(entry, targetPath, options);
#endif
    }

    private void ExtractHardLink(
        ArchiveEntry entry,
        string targetPath,
        Dictionary<(ulong Inode, uint DevMajor, uint DevMinor), string> inodeMap,
        ExtractOptions options)
    {
        if (entry.LinkName is { Length: > 0 })
        {
            var linkTargetPath = BuildSafePath(Path.GetDirectoryName(targetPath)!, entry.LinkName, options);
            if (_platformFileSystem.TryCreateHardLink(targetPath, linkTargetPath, out var error))
            {
                return;
            }

            ThrowIfStrict(options, $"Failed to create hard link '{targetPath}' -> '{linkTargetPath}'", error);
        }

        var key = GetInodeKey(entry, options.DeviceIndependentHardlinks);
        string? inodeLinkError = null;
        var hasExisting = inodeMap.TryGetValue(key, out var existingPath);
        if (hasExisting
            && _platformFileSystem.TryCreateHardLink(targetPath, existingPath!, out inodeLinkError))
        {
            return;
        }

        if (hasExisting)
        {
            ThrowIfStrict(options, $"Failed to create hard link '{targetPath}' from inode map target '{existingPath}'", inodeLinkError);
        }

        ExtractRegularLikeFile(entry, targetPath, options);
        RegisterInodeMapping(entry, targetPath, inodeMap, options.DeviceIndependentHardlinks);
    }

    private static (ulong Inode, uint DevMajor, uint DevMinor) GetInodeKey(ArchiveEntry entry, bool deviceIndependent)
    {
        if (deviceIndependent)
        {
            return (entry.Metadata.Inode, 0, 0);
        }

        return (entry.Metadata.Inode, entry.Metadata.DeviceMajor, entry.Metadata.DeviceMinor);
    }

    private static void RegisterInodeMapping(
        ArchiveEntry entry,
        string path,
        Dictionary<(ulong Inode, uint DevMajor, uint DevMinor), string> map,
        bool deviceIndependent)
    {
        if (entry.Metadata.Inode == 0)
        {
            return;
        }

        map[GetInodeKey(entry, deviceIndependent)] = path;
    }

    private static string BuildSafePath(string destinationDirectory, string entryName, ExtractOptions options)
    {
        var normalized = NormalizeEntryPath(entryName, options);
        var relative = normalized.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var combined = Path.GetFullPath(Path.Combine(destinationDirectory, relative));
        var root = Path.GetFullPath(destinationDirectory);
        if (!IsPathWithinRoot(combined, root))
        {
            throw new InvalidDataException($"Entry '{entryName}' escapes destination directory.");
        }

        return combined;
    }

    private static bool IsPathWithinRoot(string candidatePath, string rootPath)
    {
        var comparison = RuntimePlatform.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var normalizedRoot = rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var rootWithSeparator = normalizedRoot + Path.DirectorySeparatorChar;

        return string.Equals(candidatePath, normalizedRoot, comparison)
               || candidatePath.StartsWith(rootWithSeparator, comparison);
    }

    private static void EnsureParentDirectory(string path, bool makeDirectories)
    {
        var parent = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(parent) || Directory.Exists(parent))
        {
            return;
        }

        if (!makeDirectories)
        {
            throw new DirectoryNotFoundException($"Parent directory '{parent}' does not exist. Enable MakeDirectories to create it.");
        }

        Directory.CreateDirectory(parent);
    }

    private static string NormalizeEntryPath(string entryName, ExtractOptions options)
    {
        var normalizedInput = entryName.Replace('\\', '/');
        if (!IsAbsoluteArchivePath(entryName, normalizedInput))
        {
            return PathPatternMatcher.NormalizeArchivePath(entryName);
        }

        if (options.AbsolutePathPolicy == AbsolutePathPolicy.Reject)
        {
            throw new InvalidDataException($"Entry '{entryName}' is absolute and AbsolutePathPolicy is Reject.");
        }

        var stripped = entryName;
        if (Path.IsPathRooted(stripped))
        {
            var root = Path.GetPathRoot(stripped);
            if (!string.IsNullOrEmpty(root) && stripped.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                stripped = stripped[root.Length..];
            }
        }

        stripped = stripped.Replace('\\', '/').TrimStart('/');
        if (stripped.Length == 0)
        {
            throw new InvalidDataException($"Entry '{entryName}' resolves to an empty relative path after stripping root.");
        }

        return PathPatternMatcher.NormalizeArchivePath(stripped);
    }

    private static bool IsAbsoluteArchivePath(string rawPath, string normalizedPath)
    {
        return Path.IsPathRooted(rawPath)
               || normalizedPath.StartsWith("/", StringComparison.Ordinal)
               || (normalizedPath.Length >= 2
                   && IsAsciiLetter(normalizedPath[0])
                   && normalizedPath[1] == ':');
    }

    private static bool IsAsciiLetter(char c)
    {
        return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
    }

    private static void TryDeleteFileSystemNode(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
            return;
        }

        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static void TryRestoreMtime(string path, long unixSeconds)
    {
        if (unixSeconds <= 0)
        {
            return;
        }

        var timestamp = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
        if (Directory.Exists(path))
        {
            Directory.SetLastWriteTimeUtc(path, timestamp.UtcDateTime);
            return;
        }

        if (File.Exists(path))
        {
            File.SetLastWriteTimeUtc(path, timestamp.UtcDateTime);
        }
    }

    private void ExtractSpecialFile(ArchiveEntry entry, string targetPath, ExtractOptions options)
    {
        if (File.Exists(targetPath) || Directory.Exists(targetPath))
        {
            if (!options.Overwrite)
            {
                return;
            }

            TryDeleteFileSystemNode(targetPath);
        }

        if (!options.RestoreSpecialFiles)
        {
            ExtractRegularLikeFile(new ArchiveEntry
            {
                Name = entry.Name,
                LinkName = null,
                Data = Array.Empty<byte>(),
                Metadata = entry.Metadata,
            }, targetPath, options);
            return;
        }

        var permissions = entry.Metadata.UnixPermissions;
        string? createError;
        bool created;
        switch (entry.Metadata.FileType)
        {
            case CpioFileType.Fifo:
                created = _platformFileSystem.TryCreateFifo(targetPath, permissions, out createError);
                break;
            case CpioFileType.CharacterDevice:
                created = _platformFileSystem.TryCreateCharacterDevice(
                    targetPath,
                    permissions,
                    entry.Metadata.RDeviceMajor,
                    entry.Metadata.RDeviceMinor,
                    out createError);
                break;
            case CpioFileType.BlockDevice:
                created = _platformFileSystem.TryCreateBlockDevice(
                    targetPath,
                    permissions,
                    entry.Metadata.RDeviceMajor,
                    entry.Metadata.RDeviceMinor,
                    out createError);
                break;
            default:
                created = false;
                createError = null;
                break;
        }

        if (!created)
        {
            ThrowIfStrict(options, $"Failed to create special file '{targetPath}'", createError);
        }

        if (!created && options.FallbackToRegularFileForUnsupportedSpecialFiles)
        {
            ExtractRegularLikeFile(new ArchiveEntry
            {
                Name = entry.Name,
                LinkName = null,
                Data = Array.Empty<byte>(),
                Metadata = entry.Metadata,
            }, targetPath, options);
        }
    }

    private void ApplyMetadataBestEffort(string targetPath, ArchiveEntry entry, ExtractOptions options)
    {
        var isSymlink = entry.Metadata.FileType == CpioFileType.SymbolicLink;

        if (options.RestorePermissions && !isSymlink)
        {
            var ok = _platformFileSystem.TrySetPermissions(targetPath, entry.Metadata.UnixPermissions, followSymlink: true, out var error);
            ThrowIfStrict(options, $"Failed to restore permissions on '{targetPath}'", error, ok);
        }

        if (options.RestoreOwnership)
        {
            var ok = _platformFileSystem.TrySetOwnership(
                targetPath,
                entry.Metadata.UserId,
                entry.Metadata.GroupId,
                followSymlink: !isSymlink,
                out var error);
            ThrowIfStrict(options, $"Failed to restore ownership on '{targetPath}'", error, ok);
        }

        if (options.RestoreExtendedAttributes && entry.Metadata.ExtendedAttributes.Count > 0)
        {
            foreach (var (name, value) in entry.Metadata.ExtendedAttributes)
            {
                var ok = _platformFileSystem.TrySetExtendedAttribute(
                    targetPath,
                    name,
                    value,
                    followSymlink: !isSymlink,
                    out var error);
                ThrowIfStrict(options, $"Failed to restore xattr '{name}' on '{targetPath}'", error, ok);
            }
        }
    }

    private void ValidatePlatformCapabilities(ExtractOptions options)
    {
        if (!options.StrictPlatformCompatibility)
        {
            return;
        }

        var caps = _platformFileSystem.Capabilities;
        if (options.RestoreSpecialFiles && !caps.SupportsSpecialFiles)
        {
            throw new PlatformNotSupportedException("Strict mode: platform does not support special file restoration.");
        }

        if (options.RestorePermissions && !caps.SupportsUnixPermissions)
        {
            throw new PlatformNotSupportedException("Strict mode: platform does not support Unix permission restoration.");
        }

        if (options.RestoreOwnership && !caps.SupportsUnixOwnership)
        {
            throw new PlatformNotSupportedException("Strict mode: platform does not support Unix ownership restoration.");
        }

        if (options.RestoreExtendedAttributes && !caps.SupportsExtendedAttributes)
        {
            throw new PlatformNotSupportedException("Strict mode: platform does not support extended attribute restoration.");
        }
    }

    private static void ThrowIfStrict(ExtractOptions options, string message, string? error, bool operationSucceeded = false)
    {
        if (!options.StrictPlatformCompatibility || operationSucceeded)
        {
            return;
        }

        throw new IOException(error is { Length: > 0 } ? $"{message}: {error}" : message);
    }

    private static ArchiveEntry TransformEntry(ArchiveEntry entry, IReadOnlyDictionary<string, string> renameMap)
    {
        return new ArchiveEntry
        {
            Name = ApplyRename(entry.Name, renameMap),
            LinkName = entry.LinkName is null ? null : ApplyRename(entry.LinkName, renameMap),
            Data = entry.Data,
            Metadata = entry.Metadata,
        };
    }

    private static string ApplyRename(string path, IReadOnlyDictionary<string, string> renameMap)
    {
        var normalizedPath = PathPatternMatcher.NormalizeArchivePath(path);
        if (renameMap.TryGetValue(normalizedPath, out var renamed))
        {
            return renamed;
        }

        return path.Replace('\\', '/');
    }

    private static IReadOnlyDictionary<string, string> NormalizeRenameMap(IReadOnlyDictionary<string, string> renameMap)
    {
        var normalized = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in renameMap)
        {
            normalized[PathPatternMatcher.NormalizeArchivePath(key)] = PathPatternMatcher.NormalizeArchivePath(value);
        }

        return normalized;
    }

    private static IReadOnlyList<string> ResolveIncludePatterns(ExtractOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.PatternFilePath) || !File.Exists(options.PatternFilePath))
        {
            return options.IncludePatterns;
        }

        var merged = new List<string>(options.IncludePatterns);
        foreach (var line in File.ReadLines(options.PatternFilePath))
        {
            var trimmed = line.Trim();
            if (trimmed.Length > 0)
            {
                merged.Add(trimmed);
            }
        }

        return merged;
    }

    private static bool ShouldInclude(
        string entryName,
        IReadOnlyList<string> includePatterns,
        IReadOnlyList<string> excludePatterns,
        bool nonMatching)
    {
        if (includePatterns.Count > 0)
        {
            var matched = PathPatternMatcher.MatchesAny(entryName, includePatterns);
            if (nonMatching ? matched : !matched)
            {
                return false;
            }
        }

        return excludePatterns.Count == 0 || !PathPatternMatcher.MatchesAny(entryName, excludePatterns);
    }
}

