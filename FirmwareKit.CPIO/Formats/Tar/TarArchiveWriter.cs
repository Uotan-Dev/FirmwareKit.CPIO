using FirmwareKit.CPIO.Model;
using FirmwareKit.CPIO.Writing;
#if NET7_0_OR_GREATER
using System.Formats.Tar;
using System.Text;

namespace FirmwareKit.CPIO.Formats.Tar;

/// <summary>
/// Writes TAR-family archives from normalized archive entries.
/// </summary>
public sealed class TarArchiveWriter
{
    /// <summary>
    /// Writes all provided entries to a TAR stream.
    /// </summary>
    /// <param name="stream">Destination archive stream.</param>
    /// <param name="entries">Entries to write.</param>
    /// <param name="format">Target archive format.</param>
    /// <param name="options">Optional write options.</param>
    public void WriteAll(Stream stream, IEnumerable<ArchiveEntry> entries, ArchiveFormat format, WriteOptions? options = null)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(stream);
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(entries);

        var tarFormat = format == ArchiveFormat.Tar ? TarEntryFormat.Pax : TarEntryFormat.Ustar;
        using var writer = new TarWriter(stream, tarFormat, leaveOpen: true);
        foreach (var entry in entries)
        {
            var tarEntry = CreateTarEntry(entry, format);
            writer.WriteEntry(tarEntry);
        }
    }

    private static TarEntry CreateTarEntry(ArchiveEntry entry, ArchiveFormat format)
    {
        var entryType = entry.Metadata.FileType switch
        {
            CpioFileType.Directory => TarEntryType.Directory,
            CpioFileType.SymbolicLink => TarEntryType.SymbolicLink,
            CpioFileType.HardLink => TarEntryType.HardLink,
            CpioFileType.CharacterDevice => TarEntryType.CharacterDevice,
            CpioFileType.BlockDevice => TarEntryType.BlockDevice,
            CpioFileType.Fifo => TarEntryType.Fifo,
            _ => TarEntryType.RegularFile,
        };

        var name = entryType == TarEntryType.Directory && !entry.Name.EndsWith("/", StringComparison.Ordinal)
            ? entry.Name + "/"
            : entry.Name;

        TarEntry tarEntry;
        if (format == ArchiveFormat.Tar)
        {
            tarEntry = new PaxTarEntry(entryType, name, BuildPaxExtendedAttributes(entry));
        }
        else
        {
            tarEntry = new UstarTarEntry(entryType, name);
        }

        tarEntry.Mode = (UnixFileMode)(entry.Metadata.UnixPermissions & 0x0FFF);
        tarEntry.Uid = checked((int)entry.Metadata.UserId);
        tarEntry.Gid = checked((int)entry.Metadata.GroupId);
        if (entry.Metadata.ModificationTimeUnixSeconds > 0)
        {
            tarEntry.ModificationTime = DateTimeOffset.FromUnixTimeSeconds(entry.Metadata.ModificationTimeUnixSeconds);
        }

        if (entryType is TarEntryType.SymbolicLink or TarEntryType.HardLink)
        {
            tarEntry.LinkName = entry.LinkName ?? string.Empty;
        }

        if (entryType == TarEntryType.RegularFile)
        {
            tarEntry.DataStream = new MemoryStream(entry.Data, writable: false);
        }

        return tarEntry;
    }

    private static IEnumerable<KeyValuePair<string, string>> BuildPaxExtendedAttributes(ArchiveEntry entry)
    {
        if (entry.Metadata.ExtendedAttributes.Count == 0)
        {
            return Array.Empty<KeyValuePair<string, string>>();
        }

        var result = new List<KeyValuePair<string, string>>(entry.Metadata.ExtendedAttributes.Count);
        foreach (var (key, value) in entry.Metadata.ExtendedAttributes)
        {
            var paxKey = key.StartsWith("SCHILY.xattr.", StringComparison.Ordinal)
                ? key
                : "SCHILY.xattr." + key;
            result.Add(new KeyValuePair<string, string>(paxKey, Encoding.UTF8.GetString(value)));
        }

        return result;
    }
}
#else
namespace FirmwareKit.CPIO.Formats.Tar;

/// <summary>
/// Writes TAR-family archives from normalized archive entries.
/// </summary>
public sealed class TarArchiveWriter
{
    /// <summary>
    /// Writes all provided entries to a TAR stream.
    /// </summary>
    /// <param name="stream">Destination archive stream.</param>
    /// <param name="entries">Entries to write.</param>
    /// <param name="format">Target archive format.</param>
    /// <param name="options">Optional write options.</param>
    public void WriteAll(Stream stream, IEnumerable<ArchiveEntry> entries, ArchiveFormat format, WriteOptions? options = null)
    {
        throw new NotSupportedException("TAR support requires .NET 7.0 or greater for this target framework.");
    }
}
#endif

