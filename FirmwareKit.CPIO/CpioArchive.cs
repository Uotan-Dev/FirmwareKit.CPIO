using FirmwareKit.CPIO.Creation;
using FirmwareKit.CPIO.Extraction;
using FirmwareKit.CPIO.Formats.Cpio;
using FirmwareKit.CPIO.Formats.Tar;
using FirmwareKit.CPIO.Internal;
using FirmwareKit.CPIO.Model;
using FirmwareKit.CPIO.Writing;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace FirmwareKit.CPIO;

/// <summary>
/// High-level archive API for reading GNU cpio/tar family formats.
/// </summary>
public sealed class CpioArchive
{
    private readonly CpioArchiveReader _cpioReader = new();
    private readonly CpioArchiveWriter _cpioWriter = new();
    private readonly TarArchiveReader _tarReader = new();
    private readonly TarArchiveWriter _tarWriter = new();
    private readonly CpioExtractor _extractor;

    /// <summary>
    /// Initializes a new instance of the <see cref="CpioArchive"/> class.
    /// </summary>
    /// <param name="extractor">Optional extractor used by extraction-related APIs. When null, a default extractor is created.</param>
    public CpioArchive(CpioExtractor? extractor = null)
    {
        _extractor = extractor ?? new CpioExtractor();
    }

    /// <summary>
    /// Reads all entries from an archive stream into memory.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    /// <returns>A list containing all archive entries.</returns>
    public IReadOnlyList<ArchiveEntry> ReadAll(Stream stream, ArchiveFormat? formatHint = null)
    {
        return ReadEntries(stream, formatHint).ToList();
    }

    /// <summary>
    /// Reads entries from an archive stream as a lazy sequence.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    /// <returns>An enumerable that yields archive entries as they are read.</returns>
    public IEnumerable<ArchiveEntry> ReadEntries(Stream stream, ArchiveFormat? formatHint = null)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(stream);
        if (formatHint is null && !stream.CanSeek)
        {
            throw new NotSupportedException("Format hint is required when reading from a non-seekable stream.");
        }

        var format = formatHint ?? DetectFormat(stream);
        return format switch
        {
            ArchiveFormat.Tar or ArchiveFormat.Ustar => _tarReader.ReadEntries(stream),
            _ => _cpioReader.ReadEntries(stream, format),
        };
    }

    /// <summary>
    /// Asynchronously reads entries from an archive stream.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous enumeration.</param>
    /// <returns>An asynchronous sequence of archive entries.</returns>
    public async IAsyncEnumerable<ArchiveEntry> ReadEntriesAsync(
        Stream stream,
        ArchiveFormat? formatHint = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(stream);
        if (formatHint is null && !stream.CanSeek)
        {
            throw new NotSupportedException("Format hint is required when reading from a non-seekable stream.");
        }

        var format = formatHint ?? DetectFormat(stream);
        if (format is ArchiveFormat.Tar or ArchiveFormat.Ustar)
        {
            await foreach (var entry in _tarReader.ReadEntriesAsync(stream, cancellationToken))
            {
                yield return entry;
            }

            yield break;
        }

        await foreach (var entry in _cpioReader.ReadEntriesAsync(stream, format, cancellationToken))
        {
            yield return entry;
        }
    }

    /// <summary>
    /// Asynchronously reads all entries from an archive stream into memory.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task that completes with a list containing all archive entries.</returns>
    public async Task<IReadOnlyList<ArchiveEntry>> ReadAllAsync(
        Stream stream,
        ArchiveFormat? formatHint = null,
        CancellationToken cancellationToken = default)
    {
        var list = new List<ArchiveEntry>();
        await foreach (var entry in ReadEntriesAsync(stream, formatHint, cancellationToken))
        {
            list.Add(entry);
        }

        return list;
    }

    /// <summary>
    /// Returns lightweight archive entries suitable for listing and inspection.
    /// This is the closest library-level equivalent to GNU cpio's <c>-t</c> / <c>--list</c> mode.
    /// </summary>
    public IReadOnlyList<ArchiveEntrySummary> ListEntries(Stream stream, ArchiveFormat? formatHint = null)
    {
        return ReadEntries(stream, formatHint).Select(ToSummary).ToList();
    }

    /// <summary>
    /// Asynchronously returns lightweight archive entries suitable for listing and inspection.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous enumeration.</param>
    /// <returns>An asynchronous sequence of lightweight archive entry summaries.</returns>
    public async IAsyncEnumerable<ArchiveEntrySummary> ListEntriesAsync(
        Stream stream,
        ArchiveFormat? formatHint = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var entry in ReadEntriesAsync(stream, formatHint, cancellationToken))
        {
            yield return ToSummary(entry);
        }
    }

    /// <summary>
    /// Validates the archive structure and, for CRC archives, verifies payload checksums.
    /// </summary>
    public void VerifyArchive(Stream stream, ArchiveFormat? formatHint = null)
    {
        foreach (var _ in ReadEntries(stream, formatHint))
        {
        }
    }

    /// <summary>
    /// Asynchronously validates the archive structure and, for CRC archives, verifies payload checksums.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the verification operation.</returns>
    public async Task VerifyArchiveAsync(
        Stream stream,
        ArchiveFormat? formatHint = null,
        CancellationToken cancellationToken = default)
    {
        await foreach (var _ in ReadEntriesAsync(stream, formatHint, cancellationToken))
        {
        }
    }

    /// <summary>
    /// Extracts archive entries to a destination directory.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <param name="destinationDirectory">Target directory path.</param>
    /// <param name="options">Optional extraction behavior options.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    public void ExtractToDirectory(Stream stream, string destinationDirectory, ExtractOptions? options = null, ArchiveFormat? formatHint = null)
    {
        var entries = ReadEntries(stream, formatHint);
        _extractor.ExtractToDirectory(entries, destinationDirectory, options);
    }

    /// <summary>
    /// Reads all archive entries using configured buffered I/O options.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    /// <param name="ioOptions">Buffered I/O settings.</param>
    /// <returns>A list containing all archive entries.</returns>
    public IReadOnlyList<ArchiveEntry> ReadAllWithIoOptions(Stream stream, ArchiveFormat? formatHint, ArchiveIoOptions ioOptions)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(ioOptions);
        var buffered = CreateBufferedReadStream(stream, ioOptions);
        return ReadAll(buffered, formatHint);
    }

    /// <summary>
    /// Saves all entries to an archive stream using configured buffered I/O options.
    /// </summary>
    /// <param name="stream">Destination archive stream.</param>
    /// <param name="entries">Entries to write.</param>
    /// <param name="format">Archive format to write.</param>
    /// <param name="options">Optional write behavior options.</param>
    /// <param name="ioOptions">Buffered I/O settings.</param>
    public void SaveAllWithIoOptions(
        Stream stream,
        IEnumerable<ArchiveEntry> entries,
        ArchiveFormat format,
        WriteOptions? options,
        ArchiveIoOptions ioOptions)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(ioOptions);
        var buffered = CreateBufferedWriteStream(stream, ioOptions);
        SaveAll(buffered, entries, format, options);
        buffered.Flush();
        PadToBlockBoundary(stream, ioOptions);
    }

    /// <summary>
    /// Extracts archive entries to a destination directory using configured buffered I/O options.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <param name="destinationDirectory">Target directory path.</param>
    /// <param name="options">Optional extraction behavior options.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    /// <param name="ioOptions">Buffered I/O settings.</param>
    public void ExtractToDirectoryWithIoOptions(
        Stream stream,
        string destinationDirectory,
        ExtractOptions? options,
        ArchiveFormat? formatHint,
        ArchiveIoOptions ioOptions)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(ioOptions);
        var buffered = CreateBufferedReadStream(stream, ioOptions);
        ExtractToDirectory(buffered, destinationDirectory, options, formatHint);
    }

    /// <summary>
    /// Opens an archive stream from a caller-provided factory and reads all entries.
    /// </summary>
    /// <param name="openArchiveStream">Factory that opens the archive stream.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    /// <returns>A list containing all archive entries.</returns>
    public IReadOnlyList<ArchiveEntry> ReadAllFromProvider(Func<Stream> openArchiveStream, ArchiveFormat? formatHint = null)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(openArchiveStream);
        using var stream = openArchiveStream();
        return ReadAll(stream, formatHint);
    }

    /// <summary>
    /// Opens an archive from a local or remote location and reads all entries.
    /// </summary>
    /// <param name="archiveLocation">Archive location string, such as a local path or host-based location.</param>
    /// <param name="access">Requested file access mode.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    /// <param name="locationOptions">Optional location handling options.</param>
    /// <returns>A list containing all archive entries.</returns>
    public IReadOnlyList<ArchiveEntry> ReadAllFromLocation(
        string archiveLocation,
        FileAccess access = FileAccess.Read,
        ArchiveFormat? formatHint = null,
        ArchiveLocationOptions? locationOptions = null)
    {
        using var stream = OpenArchiveLocationStream(archiveLocation, access, locationOptions);
        return ReadAll(stream, formatHint);
    }

    /// <summary>
    /// Reads all entries from a multi-volume archive stream sequence.
    /// </summary>
    /// <param name="volumes">Ordered sequence of volume streams.</param>
    /// <param name="format">Archive format to parse.</param>
    /// <param name="onVolumeChanged">Optional callback invoked when the active volume index changes.</param>
    /// <returns>A list containing all archive entries.</returns>
    public IReadOnlyList<ArchiveEntry> ReadAllFromVolumes(
        IEnumerable<Stream> volumes,
        ArchiveFormat format,
        Action<int>? onVolumeChanged = null)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(volumes);
        using var concatenated = new ConcatenatedReadStream(volumes, onVolumeChanged);
        return ReadAll(concatenated, format);
    }

    /// <summary>
    /// Writes entries to a multi-volume archive, splitting output by the configured maximum volume size.
    /// </summary>
    /// <param name="entries">Entries to write.</param>
    /// <param name="format">Archive format to write.</param>
    /// <param name="openVolume">Factory that opens each destination volume stream by index.</param>
    /// <param name="maxVolumeSizeBytes">Maximum size of each volume in bytes.</param>
    /// <param name="options">Optional write behavior options.</param>
    /// <param name="onVolumeCompleted">Optional callback invoked when a volume is completed.</param>
    public void SaveAllMultiVolume(
        IEnumerable<ArchiveEntry> entries,
        ArchiveFormat format,
        Func<int, Stream> openVolume,
        long maxVolumeSizeBytes,
        WriteOptions? options = null,
        Action<int>? onVolumeCompleted = null)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(entries);
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(openVolume);
        if (maxVolumeSizeBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxVolumeSizeBytes), "Max volume size must be greater than zero.");
        }

        using var stream = new MultiVolumeWriteStream(openVolume, maxVolumeSizeBytes, onVolumeCompleted);
        SaveAll(stream, entries, format, options);
        stream.Flush();
    }

    /// <summary>
    /// Creates an archive from a textual file list stream similar to GNU copy-out workflows.
    /// </summary>
    public void SaveFromFileList(
        Stream archiveStream,
        string sourceDirectory,
        Stream fileListStream,
        ArchiveFormat format,
        FileListOptions? fileListOptions = null,
        WriteOptions? writeOptions = null,
        ArchiveIoOptions? ioOptions = null)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(archiveStream);
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(fileListStream);
        ThrowIfNullOrWhiteSpace(sourceDirectory, nameof(sourceDirectory));

        var root = Path.GetFullPath(sourceDirectory);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"Source directory '{sourceDirectory}' does not exist.");
        }

        var listOpts = fileListOptions ?? new FileListOptions();
        var listPaths = ParseFileList(fileListStream, listOpts.NullTerminatedInput);
        var patterns = ResolvePatterns(listOpts);
        var selectedPaths = ApplyPatternSelection(listPaths, patterns, listOpts.NonMatching);
        var entries = EnumerateEntriesFromFileList(root, selectedPaths, listOpts.DereferenceSymlinks);

        if (ioOptions is null)
        {
            SaveAll(archiveStream, entries, format, writeOptions);
            return;
        }

        SaveAllWithIoOptions(archiveStream, entries, format, writeOptions, ioOptions);
    }

    /// <summary>
    /// Returns detailed list lines for entries, similar to verbose list output in archive tools.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    /// <returns>A list of formatted detail lines for each entry.</returns>
    public IReadOnlyList<string> ListEntriesDetailed(Stream stream, ArchiveFormat? formatHint = null)
    {
        return ReadEntries(stream, formatHint).Select(FormatDetailedListLine).ToList();
    }

    /// <summary>
    /// Extracts matched regular-file payloads to an output stream using pattern-based filtering.
    /// </summary>
    /// <param name="archiveStream">Source archive stream.</param>
    /// <param name="outputStream">Destination payload stream.</param>
    /// <param name="patterns">Optional include patterns.</param>
    /// <param name="nonMatching">When true, writes entries that do not match the provided patterns.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    public void ExtractToStream(
        Stream archiveStream,
        Stream outputStream,
        IReadOnlyList<string>? patterns = null,
        bool nonMatching = false,
        ArchiveFormat? formatHint = null)
    {
        ExtractToStream(
            archiveStream,
            outputStream,
            new ExtractToStreamOptions
            {
                Patterns = patterns ?? Array.Empty<string>(),
                NonMatching = nonMatching,
            },
            formatHint);
    }

    /// <summary>
    /// Extracts matched regular-file payloads to an output stream using extraction-to-stream options.
    /// </summary>
    /// <param name="archiveStream">Source archive stream.</param>
    /// <param name="outputStream">Destination payload stream.</param>
    /// <param name="options">Extraction-to-stream options, including filtering and progress output.</param>
    /// <param name="formatHint">Optional format hint used to skip format auto-detection.</param>
    public void ExtractToStream(
        Stream archiveStream,
        Stream outputStream,
        ExtractToStreamOptions options,
        ArchiveFormat? formatHint = null)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(archiveStream);
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(outputStream);
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(options);

        var entries = ReadEntries(archiveStream, formatHint);
        var effectivePatterns = ResolveStreamPatterns(options);
        foreach (var entry in entries)
        {
            if (entry.Metadata.FileType != CpioFileType.Regular)
            {
                continue;
            }

            var matched = effectivePatterns.Count == 0 || PathPatternMatcher.MatchesAny(entry.Name, effectivePatterns);
            if (options.NonMatching ? matched : !matched)
            {
                continue;
            }

            EmitExtractStreamProgress(entry, options);
            outputStream.Write(entry.Data, 0, entry.Data.Length);
        }
    }

    /// <summary>
    /// Copies a filesystem tree to a destination directory using archive semantics.
    /// This is the closest library-level equivalent to GNU cpio <c>-p</c> / <c>--pass-through</c>.
    /// </summary>
    public void CopyPass(string sourceDirectory, string destinationDirectory, ExtractOptions? options = null, bool dereferenceSymlinks = false)
    {
        ThrowIfNullOrWhiteSpace(sourceDirectory, nameof(sourceDirectory));
        ThrowIfNullOrWhiteSpace(destinationDirectory, nameof(destinationDirectory));

        var root = Path.GetFullPath(sourceDirectory);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"Source directory '{sourceDirectory}' does not exist.");
        }

        var entries = EnumerateFileSystemEntries(root, dereferenceSymlinks);
        _extractor.ExtractToDirectory(entries, destinationDirectory, options);
    }

    /// <summary>
    /// Writes all entries to an archive stream.
    /// </summary>
    /// <param name="stream">Destination archive stream.</param>
    /// <param name="entries">Entries to write.</param>
    /// <param name="format">Archive format to write.</param>
    /// <param name="options">Optional write behavior options.</param>
    public void SaveAll(Stream stream, IEnumerable<ArchiveEntry> entries, ArchiveFormat format, WriteOptions? options = null)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(stream);
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(entries);
        var opts = options ?? new WriteOptions();
        var preparedEntries = PrepareEntriesForWrite(entries, opts);

        if (opts.AppendExistingArchive)
        {
            if (!stream.CanSeek || !stream.CanRead)
            {
                throw new NotSupportedException("Appending requires a stream that can both seek and read.");
            }

            stream.Position = 0;
            var existingEntries = ReadEntries(stream, format).ToList();
            var mergedEntries = existingEntries.Concat(preparedEntries).ToList();

            if (opts.IgnoreDeviceNumbers || opts.RenumberInodes)
            {
                ApplyMetadataNormalization(mergedEntries, opts);
            }

            stream.Position = 0;
            stream.SetLength(0);
            WriteMergedEntries(stream, mergedEntries, format, opts);
            return;
        }

        WriteMergedEntries(stream, preparedEntries, format, opts);
    }

    private void WriteMergedEntries(Stream stream, IEnumerable<ArchiveEntry> entries, ArchiveFormat format, WriteOptions opts)
    {
        switch (format)
        {
            case ArchiveFormat.Tar:
            case ArchiveFormat.Ustar:
                _tarWriter.WriteAll(stream, entries, format, opts);
                break;
            case ArchiveFormat.NewAscii:
            case ArchiveFormat.CrcAscii:
            case ArchiveFormat.OldAscii:
            case ArchiveFormat.HpOldAscii:
            case ArchiveFormat.Binary:
            case ArchiveFormat.HpBinary:
                _cpioWriter.WriteAll(stream, entries, format, opts);
                break;
            default:
                throw new NotSupportedException($"Writing archive format '{format}' is not supported.");
        }
    }

    /// <summary>
    /// Detects the archive format by probing header bytes from a seekable stream.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <returns>The detected archive format.</returns>
    public ArchiveFormat DetectFormat(Stream stream)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(stream);
        if (!stream.CanSeek)
        {
            throw new NotSupportedException("Format detection requires a seekable stream.");
        }

        var origin = stream.Position;
        try
        {
            Span<byte> probe = stackalloc byte[512];
            var read = stream.Read(probe);
            if (read < 6)
            {
                throw new EndOfStreamException("Unexpected end of stream while detecting format.");
            }

            var cpioMagic = Encoding.ASCII.GetString(probe[..6]);
            if (cpioMagic == "070701") return ArchiveFormat.NewAscii;
            if (cpioMagic == "070702") return ArchiveFormat.CrcAscii;
            if (cpioMagic == "070707") return ArchiveFormat.OldAscii;

            if (read >= 2)
            {
                var binaryMagic = (ushort)((probe[0] << 8) | probe[1]);
                var swapped = (ushort)((probe[1] << 8) | probe[0]);
                if (binaryMagic == 0x71C7 || swapped == 0x71C7)
                {
                    return ArchiveFormat.Binary;
                }
            }

            if (read >= 265)
            {
                // POSIX ustar marker at offset 257 with "ustar" prefix.
                var marker = Encoding.ASCII.GetString(probe.Slice(257, 5));
                if (marker == "ustar")
                {
                    return ArchiveFormat.Ustar;
                }
            }

            if (read >= 512 && IsLikelyTarHeader(probe[..512]))
            {
                return ArchiveFormat.Tar;
            }

            throw new InvalidDataException("Unknown archive format.");
        }
        finally
        {
            stream.Position = origin;
        }
    }

    private static bool IsLikelyTarHeader(ReadOnlySpan<byte> header)
    {
        if (header.Length < 512)
        {
            return false;
        }

        uint expected = ParseTarOctal(header.Slice(148, 8));
        uint actual = 0;
        for (var i = 0; i < 512; i++)
        {
            actual += i is >= 148 and < 156 ? (byte)' ' : header[i];
        }

        return expected == actual;
    }

    private static uint ParseTarOctal(ReadOnlySpan<byte> octal)
    {
        uint value = 0;
        foreach (var b in octal)
        {
            if (b is 0 or (byte)' ')
            {
                break;
            }

            if (b < (byte)'0' || b > (byte)'7')
            {
                return 0;
            }

            value = (value * 8) + (uint)(b - (byte)'0');
        }

        return value;
    }

    private static IReadOnlyList<ArchiveEntry> PrepareEntriesForWrite(IEnumerable<ArchiveEntry> entries, WriteOptions options)
    {
        var normalizedRenameMap = NormalizeRenameMap(options.RenameMap);
        var transformed = new List<ArchiveEntry>();

        foreach (var entry in entries)
        {
            var renamedName = ApplyRename(entry.Name, normalizedRenameMap);
            if (!ShouldInclude(renamedName, options.IncludePatterns, options.ExcludePatterns))
            {
                continue;
            }

            transformed.Add(new ArchiveEntry
            {
                Name = renamedName,
                LinkName = entry.LinkName is null ? null : ApplyRename(entry.LinkName, normalizedRenameMap),
                Data = entry.Data,
                Metadata = ApplyOwnerOverride(CloneMetadata(entry.Metadata), options),
            });
        }

        if (options.IgnoreDeviceNumbers || options.RenumberInodes)
        {
            ApplyMetadataNormalization(transformed, options);
        }

        return transformed;
    }

    private static void ApplyMetadataNormalization(List<ArchiveEntry> entries, WriteOptions options)
    {
        ulong nextInode = 1;
        var inodeMap = new Dictionary<(ulong Inode, uint DevMajor, uint DevMinor), ulong>();

        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var metadata = entry.Metadata;

            var deviceMajor = options.IgnoreDeviceNumbers ? 0U : metadata.DeviceMajor;
            var deviceMinor = options.IgnoreDeviceNumbers ? 0U : metadata.DeviceMinor;

            var inode = metadata.Inode;
            if (options.RenumberInodes && inode != 0)
            {
                var key = (metadata.Inode, deviceMajor, deviceMinor);
                if (!inodeMap.TryGetValue(key, out inode))
                {
                    inode = nextInode++;
                    inodeMap[key] = inode;
                }
            }

            entries[i] = new ArchiveEntry
            {
                Name = entry.Name,
                LinkName = entry.LinkName,
                Data = entry.Data,
                Metadata = new ArchiveEntryMetadata
                {
                    Inode = inode,
                    Mode = metadata.Mode,
                    UserId = metadata.UserId,
                    GroupId = metadata.GroupId,
                    DeviceMajor = deviceMajor,
                    DeviceMinor = deviceMinor,
                    RDeviceMajor = metadata.RDeviceMajor,
                    RDeviceMinor = metadata.RDeviceMinor,
                    LinkCount = metadata.LinkCount,
                    ModificationTimeUnixSeconds = metadata.ModificationTimeUnixSeconds,
                    Checksum = metadata.Checksum,
                    FileType = metadata.FileType,
                    UnixPermissions = metadata.UnixPermissions,
                    ExtendedAttributes = metadata.ExtendedAttributes,
                },
            };
        }
    }

    private static ArchiveEntrySummary ToSummary(ArchiveEntry entry)
    {
        return new ArchiveEntrySummary
        {
            Name = entry.Name,
            LinkName = entry.LinkName,
            DataLength = entry.Data.LongLength,
            Metadata = entry.Metadata,
        };
    }

    private static ArchiveEntryMetadata ApplyOwnerOverride(ArchiveEntryMetadata metadata, WriteOptions options)
    {
        if (!options.OwnerUserId.HasValue && !options.OwnerGroupId.HasValue)
        {
            return metadata;
        }

        return new ArchiveEntryMetadata
        {
            Inode = metadata.Inode,
            Mode = metadata.Mode,
            UserId = options.OwnerUserId ?? metadata.UserId,
            GroupId = options.OwnerGroupId ?? metadata.GroupId,
            DeviceMajor = metadata.DeviceMajor,
            DeviceMinor = metadata.DeviceMinor,
            RDeviceMajor = metadata.RDeviceMajor,
            RDeviceMinor = metadata.RDeviceMinor,
            LinkCount = metadata.LinkCount,
            ModificationTimeUnixSeconds = metadata.ModificationTimeUnixSeconds,
            Checksum = metadata.Checksum,
            FileType = metadata.FileType,
            UnixPermissions = metadata.UnixPermissions,
            ExtendedAttributes = metadata.ExtendedAttributes,
        };
    }

    private static IEnumerable<ArchiveEntry> EnumerateFileSystemEntries(string sourceRoot, bool dereferenceSymlinks)
    {
        var pending = new Stack<string>();
        pending.Push(sourceRoot);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            foreach (var directoryPath in Directory.EnumerateDirectories(current))
            {
                if (IsSymlink(directoryPath) && !dereferenceSymlinks)
                {
                    yield return BuildSymlinkEntry(directoryPath, sourceRoot, isDirectory: true);
                    continue;
                }

                pending.Push(directoryPath);
                yield return BuildDirectoryEntry(directoryPath, sourceRoot);
            }

            foreach (var filePath in Directory.EnumerateFiles(current))
            {
                if (IsSymlink(filePath) && !dereferenceSymlinks)
                {
                    yield return BuildSymlinkEntry(filePath, sourceRoot, isDirectory: false);
                    continue;
                }

                yield return BuildRegularFileEntry(filePath, sourceRoot);
            }
        }
    }

    private static ArchiveEntry BuildDirectoryEntry(string fullPath, string sourceRoot)
    {
        var permissions = GetUnixPermissions(fullPath, fallback: 0x1ED, isDirectory: true);
        return new ArchiveEntry
        {
            Name = ToArchiveRelativePath(fullPath, sourceRoot),
            LinkName = null,
            Data = Array.Empty<byte>(),
            Metadata = new ArchiveEntryMetadata
            {
                Mode = 0x4000U | (uint)permissions,
                LinkCount = 1,
                ModificationTimeUnixSeconds = new DateTimeOffset(Directory.GetLastWriteTimeUtc(fullPath)).ToUnixTimeSeconds(),
                FileType = CpioFileType.Directory,
                UnixPermissions = permissions,
            },
        };
    }

    private static ArchiveEntry BuildRegularFileEntry(string fullPath, string sourceRoot)
    {
        var permissions = GetUnixPermissions(fullPath, fallback: 0x1A4, isDirectory: false);
        return new ArchiveEntry
        {
            Name = ToArchiveRelativePath(fullPath, sourceRoot),
            LinkName = null,
            Data = File.ReadAllBytes(fullPath),
            Metadata = new ArchiveEntryMetadata
            {
                Mode = 0x8000U | (uint)permissions,
                LinkCount = 1,
                ModificationTimeUnixSeconds = new DateTimeOffset(File.GetLastWriteTimeUtc(fullPath)).ToUnixTimeSeconds(),
                FileType = CpioFileType.Regular,
                UnixPermissions = permissions,
            },
        };
    }

    private static ArchiveEntry BuildSymlinkEntry(string fullPath, string sourceRoot, bool isDirectory)
    {
        var fsInfo = isDirectory ? new DirectoryInfo(fullPath) as FileSystemInfo : new FileInfo(fullPath);
#if NET6_0_OR_GREATER
        var linkName = fsInfo.LinkTarget ?? string.Empty;
#else
        var linkName = string.Empty;
#endif

        return new ArchiveEntry
        {
            Name = ToArchiveRelativePath(fullPath, sourceRoot),
            LinkName = linkName,
            Data = Array.Empty<byte>(),
            Metadata = new ArchiveEntryMetadata
            {
                Mode = 0xA000U | 0x1FFU,
                LinkCount = 1,
                ModificationTimeUnixSeconds = new DateTimeOffset(fsInfo.LastWriteTimeUtc).ToUnixTimeSeconds(),
                FileType = CpioFileType.SymbolicLink,
                UnixPermissions = 0x1FF,
            },
        };
    }

    private static bool IsSymlink(string path)
    {
        return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    }

    private static int GetUnixPermissions(string path, int fallback, bool isDirectory)
    {
        if (RuntimePlatform.IsWindows())
        {
            return fallback;
        }

        try
        {
#if NET7_0_OR_GREATER
            var mode = (int)File.GetUnixFileMode(path);
            return mode & 0x0FFF;
#else
            return fallback;
#endif
        }
        catch
        {
            return fallback;
        }
    }

    private static string ToArchiveRelativePath(string fullPath, string sourceRoot)
    {
        var relative = Path.GetRelativePath(sourceRoot, fullPath);
        return PathPatternMatcher.NormalizeArchivePath(relative);
    }

    private static Stream CreateBufferedReadStream(Stream stream, ArchiveIoOptions ioOptions)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(stream);
        return new BufferedStream(stream, ioOptions.GetBufferSize());
    }

    private static Stream CreateBufferedWriteStream(Stream stream, ArchiveIoOptions ioOptions)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(stream);
        return new BufferedStream(stream, ioOptions.GetBufferSize());
    }

    private static void PadToBlockBoundary(Stream stream, ArchiveIoOptions ioOptions)
    {
        if (!ioOptions.PadToBlockBoundary || !stream.CanWrite || !stream.CanSeek)
        {
            return;
        }

        var boundary = ioOptions.GetBufferSize();
        var remainder = stream.Position % boundary;
        if (remainder == 0)
        {
            return;
        }

        var pad = checked((int)(boundary - remainder));
        stream.Write(new byte[pad], 0, pad);
    }

    private static Stream OpenArchiveLocationStream(string archiveLocation, FileAccess access, ArchiveLocationOptions? options)
    {
        ThrowIfNullOrWhiteSpace(archiveLocation, nameof(archiveLocation));
        var opts = options ?? new ArchiveLocationOptions();

        if (!opts.ForceLocal && TryParseRemoteLocation(archiveLocation, out var host, out var path))
        {
            if (opts.OpenRemoteStream is null)
            {
                throw new NotSupportedException("Remote archive location detected but OpenRemoteStream is not configured.");
            }

            return opts.OpenRemoteStream(host!, path!, access);
        }

        var mode = access == FileAccess.Read ? FileMode.Open : FileMode.OpenOrCreate;
        var share = access == FileAccess.Read ? FileShare.Read : FileShare.None;
        return new FileStream(archiveLocation, mode, access, share);
    }

    private static bool TryParseRemoteLocation(string value, out string? host, out string? path)
    {
        host = null;
        path = null;

        if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme.Equals("ssh", StringComparison.OrdinalIgnoreCase)
                || uri.Scheme.Equals("tcp", StringComparison.OrdinalIgnoreCase)))
        {
            host = uri.Host;
            path = uri.AbsolutePath.TrimStart('/');
            return host.Length > 0 && path.Length > 0;
        }

        var index = value.IndexOf(':');
        if (index <= 0)
        {
            return false;
        }

        if (index == 1 && IsAsciiLetter(value[0]))
        {
            return false;
        }

        host = value[..index];
        path = value[(index + 1)..];
        return host.Length > 0 && path.Length > 0;
    }

    private static IReadOnlyList<string> ResolveStreamPatterns(ExtractToStreamOptions options)
    {
        var merged = new List<string>(options.Patterns);
        if (!string.IsNullOrWhiteSpace(options.PatternFilePath) && File.Exists(options.PatternFilePath))
        {
            foreach (var line in File.ReadLines(options.PatternFilePath))
            {
                var trimmed = line.Trim();
                if (trimmed.Length > 0)
                {
                    merged.Add(trimmed);
                }
            }
        }

        return merged;
    }

    private static void EmitExtractStreamProgress(ArchiveEntry entry, ExtractToStreamOptions options)
    {
        var writer = options.ProgressWriter;
        if (writer is null)
        {
            return;
        }

        if (options.Dot)
        {
            writer.Write('.');
        }

        if (options.Verbose)
        {
            var uid = entry.Metadata.UserId.ToString(CultureInfo.InvariantCulture);
            var gid = entry.Metadata.GroupId.ToString(CultureInfo.InvariantCulture);
            writer.WriteLine($"{entry.Name} uid={uid} gid={gid} size={entry.Data.LongLength}");
        }
    }

    private static IReadOnlyList<string> ParseFileList(Stream fileListStream, bool nullTerminated)
    {
        using var reader = new StreamReader(fileListStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1024, leaveOpen: true);
        var text = reader.ReadToEnd();

        if (text.Length == 0)
        {
            return Array.Empty<string>();
        }

        var parts = nullTerminated
            ? text.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            : text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries);

        return parts.Select(PathPatternMatcher.NormalizeArchivePath).Where(static p => p.Length > 0).ToList();
    }

    private static IReadOnlyList<string> ResolvePatterns(FileListOptions options)
    {
        var result = new List<string>();
        result.AddRange(options.Patterns);

        if (!string.IsNullOrWhiteSpace(options.PatternFilePath) && File.Exists(options.PatternFilePath))
        {
            foreach (var line in File.ReadLines(options.PatternFilePath))
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0)
                {
                    continue;
                }

                result.Add(trimmed);
            }
        }

        return result;
    }

    private static IReadOnlyList<string> ApplyPatternSelection(
        IReadOnlyList<string> paths,
        IReadOnlyList<string> patterns,
        bool nonMatching)
    {
        if (patterns.Count == 0)
        {
            return paths;
        }

        var selected = new List<string>(paths.Count);
        foreach (var path in paths)
        {
            var matched = PathPatternMatcher.MatchesAny(path, patterns);
            if (nonMatching ? !matched : matched)
            {
                selected.Add(path);
            }
        }

        return selected;
    }

    private static IReadOnlyList<ArchiveEntry> EnumerateEntriesFromFileList(
        string sourceRoot,
        IReadOnlyList<string> listedPaths,
        bool dereferenceSymlinks)
    {
        var result = new List<ArchiveEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var listed in listedPaths)
        {
            var normalizedListed = NormalizeListedPath(sourceRoot, listed);
            foreach (var entry in EnumerateEntriesForListedPath(sourceRoot, normalizedListed, dereferenceSymlinks))
            {
                if (seen.Add(entry.Name))
                {
                    result.Add(entry);
                }
            }
        }

        return result;
    }

    private static string NormalizeListedPath(string sourceRoot, string listedPath)
    {
        if (Path.IsPathRooted(listedPath))
        {
            var absolute = Path.GetFullPath(listedPath);
            if (!absolute.StartsWith(sourceRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Listed path '{listedPath}' is outside source directory '{sourceRoot}'.");
            }

            return PathPatternMatcher.NormalizeArchivePath(Path.GetRelativePath(sourceRoot, absolute));
        }

        return PathPatternMatcher.NormalizeArchivePath(listedPath);
    }

    private static IEnumerable<ArchiveEntry> EnumerateEntriesForListedPath(
        string sourceRoot,
        string relativePath,
        bool dereferenceSymlinks)
    {
        var fullPath = Path.GetFullPath(Path.Combine(sourceRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (Directory.Exists(fullPath))
        {
            yield return BuildDirectoryEntry(fullPath, sourceRoot);
            foreach (var nested in EnumerateFileSystemEntries(fullPath, dereferenceSymlinks))
            {
                yield return nested;
            }

            yield break;
        }

        if (File.Exists(fullPath))
        {
            if (IsSymlink(fullPath) && !dereferenceSymlinks)
            {
                yield return BuildSymlinkEntry(fullPath, sourceRoot, isDirectory: false);
            }
            else
            {
                yield return BuildRegularFileEntry(fullPath, sourceRoot);
            }

            yield break;
        }

        throw new FileNotFoundException($"Listed path '{relativePath}' does not exist under source root '{sourceRoot}'.", fullPath);
    }

    private static string FormatDetailedListLine(ArchiveEntry entry)
    {
        var mode = ToModeString(entry.Metadata);
        var mtime = entry.Metadata.ModificationTimeUnixSeconds > 0
            ? DateTimeOffset.FromUnixTimeSeconds(entry.Metadata.ModificationTimeUnixSeconds).UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss")
            : "1970-01-01 00:00:00";

        var linkSuffix = entry.Metadata.FileType is CpioFileType.SymbolicLink or CpioFileType.HardLink
            ? $" -> {entry.LinkName ?? string.Empty}"
            : string.Empty;

        return $"{mode} {entry.Metadata.LinkCount,3} {entry.Metadata.UserId,5} {entry.Metadata.GroupId,5} {entry.Data.LongLength,10} {mtime} {entry.Name}{linkSuffix}";
    }

    private static string ToModeString(ArchiveEntryMetadata metadata)
    {
        var typeChar = metadata.FileType switch
        {
            CpioFileType.Directory => 'd',
            CpioFileType.SymbolicLink => 'l',
            CpioFileType.HardLink => 'h',
            CpioFileType.BlockDevice => 'b',
            CpioFileType.CharacterDevice => 'c',
            CpioFileType.Fifo => 'p',
            _ => '-',
        };

        Span<char> mode = stackalloc char[10];
        mode[0] = typeChar;
        FillPermissionTriplet(mode, 1, (metadata.UnixPermissions >> 6) & 0x7);
        FillPermissionTriplet(mode, 4, (metadata.UnixPermissions >> 3) & 0x7);
        FillPermissionTriplet(mode, 7, metadata.UnixPermissions & 0x7);
        return new string(mode);
    }

    private static void FillPermissionTriplet(Span<char> target, int start, int bits)
    {
        target[start] = (bits & 0x4) != 0 ? 'r' : '-';
        target[start + 1] = (bits & 0x2) != 0 ? 'w' : '-';
        target[start + 2] = (bits & 0x1) != 0 ? 'x' : '-';
    }

    private static ArchiveEntryMetadata CloneMetadata(ArchiveEntryMetadata metadata)
    {
        return new ArchiveEntryMetadata
        {
            Inode = metadata.Inode,
            Mode = metadata.Mode,
            UserId = metadata.UserId,
            GroupId = metadata.GroupId,
            DeviceMajor = metadata.DeviceMajor,
            DeviceMinor = metadata.DeviceMinor,
            RDeviceMajor = metadata.RDeviceMajor,
            RDeviceMinor = metadata.RDeviceMinor,
            LinkCount = metadata.LinkCount,
            ModificationTimeUnixSeconds = metadata.ModificationTimeUnixSeconds,
            Checksum = metadata.Checksum,
            FileType = metadata.FileType,
            UnixPermissions = metadata.UnixPermissions,
            ExtendedAttributes = metadata.ExtendedAttributes,
        };
    }

    private static string ApplyRename(string path, IReadOnlyDictionary<string, string> renameMap)
    {
        var normalizedPath = PathPatternMatcher.NormalizeArchivePath(path);
        if (renameMap.TryGetValue(normalizedPath, out var renamed))
        {
            return renamed;
        }

        return normalizedPath;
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

    private static bool ShouldInclude(string entryName, IReadOnlyList<string> includePatterns, IReadOnlyList<string> excludePatterns)
    {
        if (includePatterns.Count > 0 && !PathPatternMatcher.MatchesAny(entryName, includePatterns))
        {
            return false;
        }

        return excludePatterns.Count == 0 || !PathPatternMatcher.MatchesAny(entryName, excludePatterns);
    }

    private static void ThrowIfNullOrWhiteSpace(string? value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value cannot be null or whitespace.", paramName);
        }
    }

    private static bool IsAsciiLetter(char c)
    {
        return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
    }
}

