using FirmwareKit.CPIO.Model;
#if NET7_0_OR_GREATER
using System.Formats.Tar;
using System.Runtime.CompilerServices;
using System.Text;

namespace FirmwareKit.CPIO.Formats.Tar;

/// <summary>
/// Reads TAR-family archives into normalized archive entries.
/// </summary>
public sealed class TarArchiveReader
{
    /// <summary>
    /// Reads all TAR entries from a stream into memory.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <returns>A list containing all archive entries.</returns>
    public IReadOnlyList<ArchiveEntry> ReadAll(Stream stream)
    {
        return ReadEntries(stream).ToList();
    }

    /// <summary>
    /// Reads TAR entries from a stream as a lazy sequence.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <returns>An enumerable that yields archive entries as they are read.</returns>
    public IEnumerable<ArchiveEntry> ReadEntries(Stream stream)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(stream);

        using var reader = new TarReader(stream, leaveOpen: true);
        while (reader.GetNextEntry(copyData: true) is { } tarEntry)
        {
            var fileType = tarEntry.EntryType switch
            {
                TarEntryType.Directory => CpioFileType.Directory,
                TarEntryType.SymbolicLink => CpioFileType.SymbolicLink,
                TarEntryType.HardLink => CpioFileType.HardLink,
                TarEntryType.BlockDevice => CpioFileType.BlockDevice,
                TarEntryType.CharacterDevice => CpioFileType.CharacterDevice,
                TarEntryType.Fifo => CpioFileType.Fifo,
                _ => CpioFileType.Regular,
            };

            var data = Array.Empty<byte>();
            if (tarEntry.DataStream is not null)
            {
                using var ms = new MemoryStream();
                tarEntry.DataStream.CopyTo(ms);
                data = ms.ToArray();
            }

            var mode = tarEntry.Mode;
            var uid = tarEntry.Uid;
            var gid = tarEntry.Gid;
            var xattrs = ExtractExtendedAttributes(tarEntry);

            yield return new ArchiveEntry
            {
                Name = tarEntry.Name,
                LinkName = tarEntry.LinkName,
                Data = data,
                Metadata = new ArchiveEntryMetadata
                {
                    Mode = checked((uint)(int)mode),
                    UserId = checked((uint)uid),
                    GroupId = checked((uint)gid),
                    ModificationTimeUnixSeconds = tarEntry.ModificationTime.ToUnixTimeSeconds(),
                    FileType = fileType,
                    UnixPermissions = (int)mode,
                    ExtendedAttributes = xattrs,
                },
            };
        }
    }

    /// <summary>
    /// Asynchronously reads TAR entries from a stream.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous enumeration.</param>
    /// <returns>An asynchronous sequence of archive entries.</returns>
    public async IAsyncEnumerable<ArchiveEntry> ReadEntriesAsync(
        Stream stream,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var entry in ReadEntries(stream))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return entry;
            await Task.Yield();
        }
    }

    private static IReadOnlyDictionary<string, byte[]> ExtractExtendedAttributes(TarEntry tarEntry)
    {
        if (tarEntry is not PaxTarEntry paxEntry)
        {
            return new Dictionary<string, byte[]>();
        }

        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (key, value) in paxEntry.ExtendedAttributes)
        {
            const string schilyPrefix = "SCHILY.xattr.";
            const string libarchivePrefix = "LIBARCHIVE.xattr.";

            if (key.StartsWith(schilyPrefix, StringComparison.Ordinal))
            {
                result[key[schilyPrefix.Length..]] = Encoding.UTF8.GetBytes(value);
                continue;
            }

            if (key.StartsWith(libarchivePrefix, StringComparison.Ordinal))
            {
                result[key[libarchivePrefix.Length..]] = Encoding.UTF8.GetBytes(value);
            }
        }

        return result;
    }
}
#else
using System.Runtime.CompilerServices;

namespace FirmwareKit.CPIO.Formats.Tar;

/// <summary>
/// Reads TAR-family archives into normalized archive entries.
/// </summary>
public sealed class TarArchiveReader
{
    /// <summary>
    /// Reads all TAR entries from a stream into memory.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <returns>A list containing all archive entries.</returns>
    public IReadOnlyList<ArchiveEntry> ReadAll(Stream stream)
    {
        throw new NotSupportedException("TAR support requires .NET 7.0 or greater for this target framework.");
    }

    /// <summary>
    /// Reads TAR entries from a stream as a lazy sequence.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <returns>An enumerable that yields archive entries as they are read.</returns>
    public IEnumerable<ArchiveEntry> ReadEntries(Stream stream)
    {
        throw new NotSupportedException("TAR support requires .NET 7.0 or greater for this target framework.");
    }

    /// <summary>
    /// Asynchronously reads TAR entries from a stream.
    /// </summary>
    /// <param name="stream">Source archive stream.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous enumeration.</param>
    /// <returns>An asynchronous sequence of archive entries.</returns>
    public async IAsyncEnumerable<ArchiveEntry> ReadEntriesAsync(
        Stream stream,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException("TAR support requires .NET 7.0 or greater for this target framework.");
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }
}
#endif

