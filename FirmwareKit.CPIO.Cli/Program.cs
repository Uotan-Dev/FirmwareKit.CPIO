using CommandLine;
using FirmwareKit.CPIO;
using FirmwareKit.CPIO.Creation;
using FirmwareKit.CPIO.Extraction;
using FirmwareKit.CPIO.Model;
using FirmwareKit.CPIO.Writing;
using System.Globalization;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;
var exitCode = new CliApp().Run(args);
return exitCode;

internal sealed class CliApp
{
    private readonly CpioArchive _archive = new();

    public int Run(string[] args)
    {
        try
        {
            if (args.Any(arg => arg is "-h" or "--help"))
            {
                PrintUsage(Console.Out);
                return 0;
            }

            var normalizedArgs = NormalizeArguments(args);
            var parser = new Parser(settings => settings.HelpWriter = null);

            return parser
                .ParseArguments<ListVerbOptions, VerifyVerbOptions, ExtractVerbOptions, StdoutVerbOptions, CreateVerbOptions, CopyPassVerbOptions>(normalizedArgs)
                .MapResult(
                    (ListVerbOptions options) => RunList(options),
                    (VerifyVerbOptions options) => RunVerify(options),
                    (ExtractVerbOptions options) => RunExtract(options),
                    (StdoutVerbOptions options) => RunToStdout(options),
                    (CreateVerbOptions options) => RunCreate(options),
                    (CopyPassVerbOptions options) => RunCopyPass(options),
                    HandleParseErrors);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
    }

    private static string[] NormalizeArguments(string[] args)
    {
        if (args.Length == 0)
        {
            return args;
        }

        var first = args[0];
        var mappedVerb = first switch
        {
            "-i" => "extract",
            "-o" => "create",
            "-t" => "list",
            "-p" => "copy-pass",
            "cat" => "stdout",
            "copy-in" => "extract",
            "copy-out" => "create",
            "pass-through" => "copy-pass",
            "to-stdout" => "stdout",
            _ => null
        };

        if (mappedVerb is null)
        {
            return args;
        }

        var normalized = new string[args.Length];
        normalized[0] = mappedVerb;
        Array.Copy(args, 1, normalized, 1, args.Length - 1);
        return normalized;
    }

    private static int HandleParseErrors(IEnumerable<Error> errors)
    {
        var helpRequested = errors.Any(error => error.Tag is ErrorType.HelpRequestedError or ErrorType.VersionRequestedError);
        PrintUsage(helpRequested ? Console.Out : Console.Error);
        return helpRequested ? 0 : 1;
    }

    private int RunList(ListVerbOptions options)
    {
        var input = RequireInputPath(options.Input, options.File, options.Archive);
        var format = ParseOptionalFormat(options.Format);
        if (input == "-" && format is null)
        {
            throw new ArgumentException("Format is required when reading from standard input.");
        }

        using var stream = OpenInputStream(input);
        if (options.Verbose || options.Detailed)
        {
            foreach (var line in _archive.ListEntriesDetailed(stream, format))
            {
                Console.Out.WriteLine(line);
            }

            return 0;
        }

        foreach (var entry in _archive.ListEntries(stream, format))
        {
            Console.Out.WriteLine(entry.Name);
        }

        return 0;
    }

    private int RunVerify(VerifyVerbOptions options)
    {
        var input = RequireInputPath(options.Input, options.File, options.Archive);
        var format = RequireFormatOrDetectable(options.Format, input);
        using var stream = OpenInputStream(input);
        _archive.VerifyArchive(stream, format);
        return 0;
    }

    private int RunExtract(ExtractVerbOptions options)
    {
        var input = RequireInputPath(options.Input, options.File, options.Archive);
        var destination = options.Destination ?? options.DestinationArgument;
        if (string.IsNullOrWhiteSpace(destination))
        {
            throw new ArgumentException("Destination directory is required for extract.");
        }

        var format = ParseOptionalFormat(options.Format);
        if (input == "-" && format is null)
        {
            throw new ArgumentException("Format is required when reading from standard input.");
        }

        using var stream = OpenInputStream(input);
        var extractOptions = BuildExtractOptions(options);
        _archive.ExtractToDirectory(stream, destination, extractOptions, format);
        return 0;
    }

    private int RunToStdout(StdoutVerbOptions options)
    {
        var input = RequireInputPath(options.Input, options.File, options.Archive);
        var format = RequireFormatOrDetectable(options.Format, input);
        using var stream = OpenInputStream(input);
        var extractOptions = BuildExtractToStreamOptions(options);
        _archive.ExtractToStream(stream, Console.OpenStandardOutput(), extractOptions, format);
        return 0;
    }

    private int RunCreate(CreateVerbOptions options)
    {
        var source = options.Source ?? options.SourceArgument;
        var output = options.Output ?? options.File ?? options.OutputArgument;
        if (string.IsNullOrWhiteSpace(source))
        {
            throw new ArgumentException("Source directory is required for create.");
        }

        if (string.IsNullOrWhiteSpace(output))
        {
            throw new ArgumentException("Output archive path is required for create.");
        }

        var format = ParseOptionalFormat(options.Format) ?? ArchiveFormat.NewAscii;
        var writeOptions = BuildWriteOptions(options);
        var ioOptions = BuildIoOptions(options);
        var fileListOptions = BuildFileListOptions(options);

        using var fileList = BuildFileListStream(source, fileListOptions, options);
        using var outputStream = OpenOutputStream(output);
        _archive.SaveFromFileList(outputStream, source, fileList, format, fileListOptions, writeOptions, ioOptions);
        return 0;
    }

    private int RunCopyPass(CopyPassVerbOptions options)
    {
        var source = options.Source ?? options.SourceArgument;
        var destination = options.Destination ?? options.DestinationArgument;
        if (string.IsNullOrWhiteSpace(source))
        {
            throw new ArgumentException("Source directory is required for copy-pass.");
        }

        if (string.IsNullOrWhiteSpace(destination))
        {
            throw new ArgumentException("Destination directory is required for copy-pass.");
        }

        var extractOptions = BuildExtractOptions(options);
        _archive.CopyPass(source, destination, extractOptions, options.DereferenceSymlinks);
        return 0;
    }

    private static ExtractOptions BuildExtractOptions(ICommonArchiveSelectionOptions options)
    {
        return new ExtractOptions
        {
            Overwrite = !options.NoOverwrite,
            MakeDirectories = options.MakeDirectories && !options.NoMakeDirectories,
            RestoreModificationTime = !options.NoPreserveModificationTime,
            AbsolutePathPolicy = options.RejectAbsolute ? AbsolutePathPolicy.Reject : AbsolutePathPolicy.StripRoot,
            DataSwapMode = ParseDataSwapMode(options),
            IncludePatterns = ToArrayOrEmpty(options.IncludePatterns),
            ExcludePatterns = ToArrayOrEmpty(options.ExcludePatterns),
            PatternFilePath = options.PatternFile,
            NonMatching = options.NonMatching,
            StrictPlatformCompatibility = options.StrictPlatformCompatibility,
            DeviceIndependentHardlinks = options.DeviceIndependentHardlinks,
        };
    }

    private static ExtractToStreamOptions BuildExtractToStreamOptions(StdoutVerbOptions options)
    {
        return new ExtractToStreamOptions
        {
            Patterns = ToArrayOrEmpty(options.IncludePatterns),
            PatternFilePath = options.PatternFile,
            NonMatching = options.NonMatching,
            Verbose = options.Verbose,
            Dot = options.Dot,
            NumericUidGid = !options.NonNumericUidGid,
            ProgressWriter = Console.Error,
        };
    }

    private static WriteOptions BuildWriteOptions(CreateVerbOptions options)
    {
        var (uid, gid) = string.IsNullOrWhiteSpace(options.Owner)
            ? (null, null)
            : ParseOwner(options.Owner);

        return new WriteOptions
        {
            IncludePatterns = ToArrayOrEmpty(options.IncludePatterns),
            ExcludePatterns = ToArrayOrEmpty(options.ExcludePatterns),
            RenumberInodes = options.RenumberInodes,
            IgnoreDeviceNumbers = options.IgnoreDeviceNumbers,
            AppendExistingArchive = options.AppendExistingArchive,
            OwnerUserId = uid,
            OwnerGroupId = gid,
        };
    }

    private static ArchiveIoOptions? BuildIoOptions(CreateVerbOptions options)
    {
        if (options.IoSize is null && options.BlockSize is null && !options.PadToBlockBoundary)
        {
            return null;
        }

        return new ArchiveIoOptions
        {
            IoSizeBytes = options.IoSize is null ? 512 : int.Parse(options.IoSize, CultureInfo.InvariantCulture),
            BlockSize512 = options.BlockSize is null ? null : int.Parse(options.BlockSize, CultureInfo.InvariantCulture),
            PadToBlockBoundary = options.PadToBlockBoundary,
        };
    }

    private static FileListOptions BuildFileListOptions(CreateVerbOptions options)
    {
        return new FileListOptions
        {
            NullTerminatedInput = options.NullTerminatedInput,
            Patterns = ToArrayOrEmpty(options.IncludePatterns),
            NonMatching = options.NonMatching,
            PatternFilePath = options.PatternFile,
            DereferenceSymlinks = options.DereferenceSymlinks,
        };
    }

    private static Stream BuildFileListStream(string sourceDirectory, FileListOptions options, CreateVerbOptions cliOptions)
    {
        if (!string.IsNullOrWhiteSpace(cliOptions.FileList))
        {
            return OpenInputStream(cliOptions.FileList);
        }

        var entries = Directory.EnumerateFileSystemEntries(sourceDirectory, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(sourceDirectory, path).Replace('\\', '/'))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        var stream = new MemoryStream();
        var separator = options.NullTerminatedInput ? "\0" : Environment.NewLine;
        var payload = string.Join(separator, entries) + separator;
        var bytes = Encoding.UTF8.GetBytes(payload);
        stream.Write(bytes, 0, bytes.Length);
        stream.Position = 0;
        return stream;
    }

    private static ArchiveFormat? ParseOptionalFormat(string? value)
    {
        return value is null ? null : ParseFormat(value);
    }

    private static ArchiveFormat? RequireFormatOrDetectable(string? formatValue, string inputPath)
    {
        var format = ParseOptionalFormat(formatValue);
        if (format is not null)
        {
            return format.Value;
        }

        if (inputPath == "-")
        {
            throw new ArgumentException("Format is required when reading from standard input.");
        }

        return null;
    }

    private static DataSwapMode ParseDataSwapMode(IDataSwapOptions options)
    {
        if (options.SwapBoth)
        {
            return DataSwapMode.SwapBoth;
        }

        if (options.SwapHalfwords)
        {
            return DataSwapMode.SwapHalfwords;
        }

        if (options.SwapBytes)
        {
            return DataSwapMode.SwapBytes;
        }

        return DataSwapMode.None;
    }

    private static (uint? Uid, uint? Gid) ParseOwner(string value)
    {
        var parts = value.Split(new[] { ':', '.' }, 2, StringSplitOptions.TrimEntries);
        uint? uid = null;
        uint? gid = null;

        if (parts.Length >= 1 && parts[0].Length > 0)
        {
            uid = uint.Parse(parts[0], CultureInfo.InvariantCulture);
        }

        if (parts.Length == 2 && parts[1].Length > 0)
        {
            gid = uint.Parse(parts[1], CultureInfo.InvariantCulture);
        }

        return (uid, gid);
    }

    private static ArchiveFormat ParseFormat(string value)
    {
        return value.ToLowerInvariant() switch
        {
            "bin" or "binary" => ArchiveFormat.Binary,
            "odc" or "oldascii" => ArchiveFormat.OldAscii,
            "newc" or "newascii" => ArchiveFormat.NewAscii,
            "crc" or "crcascii" => ArchiveFormat.CrcAscii,
            "tar" => ArchiveFormat.Tar,
            "ustar" => ArchiveFormat.Ustar,
            "hpodc" or "hpoldascii" => ArchiveFormat.HpOldAscii,
            "hpbin" or "hpbinary" => ArchiveFormat.HpBinary,
            _ => throw new ArgumentException($"Unsupported archive format '{value}'.")
        };
    }

    private static Stream OpenInputStream(string path)
    {
        if (path == "-")
        {
            return Console.OpenStandardInput();
        }

        return File.OpenRead(path);
    }

    private static Stream OpenOutputStream(string path)
    {
        if (path == "-")
        {
            return Console.OpenStandardOutput();
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        return File.Create(path);
    }

    private static string RequireInputPath(string? input, string? file, string? positional)
    {
        var resolvedInput = input ?? file ?? positional;
        if (string.IsNullOrWhiteSpace(resolvedInput))
        {
            throw new ArgumentException("Input archive path is required.");
        }

        return resolvedInput;
    }

    private static string[] ToArrayOrEmpty(IEnumerable<string>? values)
    {
        return values?.Where(value => !string.IsNullOrWhiteSpace(value)).ToArray() ?? Array.Empty<string>();
    }

    private static void PrintUsage(TextWriter writer)
    {
        writer.WriteLine("FirmwareKit.CPIO CLI");
        writer.WriteLine();
        writer.WriteLine("Commands:");
        writer.WriteLine("  list    -I <archive> [-H <fmt>] [-v]");
        writer.WriteLine("  verify  -I <archive> [-H <fmt>]");
        writer.WriteLine("  extract -I <archive> -D <dir> [options]");
        writer.WriteLine("  stdout  -I <archive> [options]");
        writer.WriteLine("  create  -s <dir> -O <archive> [options]");
        writer.WriteLine("  copy-pass -s <dir> -D <dir> [options]");
        writer.WriteLine();
        writer.WriteLine("Common GNU-like aliases:");
        writer.WriteLine("  -i extract   -o create   -t list   -p copy-pass");
        writer.WriteLine("  -I <archive>  -O <archive>  -F <archive>  -H <fmt>");
        writer.WriteLine("  -d make dirs  -u overwrite  -m preserve mtime  -v verbose  -V dot");
        writer.WriteLine("  --include <pattern>  --exclude <pattern>  --pattern-file <file>");
        writer.WriteLine("  --nonmatching  --io-size <bytes>  --block-size <n512>  --help");
    }
}

internal interface IDataSwapOptions
{
    bool SwapBytes { get; }

    bool SwapHalfwords { get; }

    bool SwapBoth { get; }
}

internal interface ICommonArchiveSelectionOptions : IDataSwapOptions
{
    bool MakeDirectories { get; }

    bool NoMakeDirectories { get; }

    bool NoOverwrite { get; }

    bool RejectAbsolute { get; }

    IEnumerable<string>? IncludePatterns { get; }

    IEnumerable<string>? ExcludePatterns { get; }

    string? PatternFile { get; }

    bool NonMatching { get; }

    bool StrictPlatformCompatibility { get; }

    bool DeviceIndependentHardlinks { get; }

    bool NoPreserveModificationTime { get; }
}

[Verb("list", HelpText = "List archive contents.")]
internal sealed class ListVerbOptions
{
    [Option('I', "input", HelpText = "Input archive path.")]
    public string? Input { get; set; }

    [Option('F', "file", HelpText = "Archive file path.")]
    public string? File { get; set; }

    [Value(0, MetaName = "archive", HelpText = "Archive path when using positional syntax.")]
    public string? Archive { get; set; }

    [Option('H', "format", HelpText = "Archive format.")]
    public string? Format { get; set; }

    [Option('v', "verbose", HelpText = "Show detailed listing.")]
    public bool Verbose { get; set; }

    [Option("detailed", HelpText = "Show detailed listing.")]
    public bool Detailed { get; set; }
}

[Verb("verify", HelpText = "Verify archive contents.")]
internal sealed class VerifyVerbOptions
{
    [Option('I', "input", HelpText = "Input archive path.")]
    public string? Input { get; set; }

    [Option('F', "file", HelpText = "Archive file path.")]
    public string? File { get; set; }

    [Value(0, MetaName = "archive", HelpText = "Archive path when using positional syntax.")]
    public string? Archive { get; set; }

    [Option('H', "format", HelpText = "Archive format.")]
    public string? Format { get; set; }
}

[Verb("extract", HelpText = "Extract archive contents to a directory.")]
internal sealed class ExtractVerbOptions : ICommonArchiveSelectionOptions
{
    [Option('I', "input", HelpText = "Input archive path.")]
    public string? Input { get; set; }

    [Option('F', "file", HelpText = "Archive file path.")]
    public string? File { get; set; }

    [Value(0, MetaName = "archive", HelpText = "Archive path when using positional syntax.")]
    public string? Archive { get; set; }

    [Option('D', "destination", HelpText = "Destination directory.")]
    public string? Destination { get; set; }

    [Value(1, MetaName = "destination", HelpText = "Destination directory when using positional syntax.")]
    public string? DestinationArgument { get; set; }

    [Option('H', "format", HelpText = "Archive format.")]
    public string? Format { get; set; }

    [Option('d', "make-directories", HelpText = "Create missing parent directories.")]
    public bool MakeDirectories { get; set; } = true;

    [Option("no-makedirs", HelpText = "Do not create missing parent directories.")]
    public bool NoMakeDirectories { get; set; }

    [Option('u', "overwrite", HelpText = "Overwrite existing files.")]
    public bool Overwrite { get; set; } = true;

    [Option("no-overwrite", HelpText = "Do not overwrite existing files.")]
    public bool NoOverwrite { get; set; }

    [Option('m', "preserve-modification-time", HelpText = "Preserve modification time.")]
    public bool PreserveModificationTime { get; set; } = true;

    [Option("no-preserve-modification-time", HelpText = "Do not preserve modification time.")]
    public bool NoPreserveModificationTime { get; set; }

    [Option("reject-absolute", HelpText = "Reject absolute archive paths.")]
    public bool RejectAbsolute { get; set; }

    [Option("swap-bytes", HelpText = "Swap payload bytes.")]
    public bool SwapBytes { get; set; }

    [Option("swap-halfwords", HelpText = "Swap payload halfwords.")]
    public bool SwapHalfwords { get; set; }

    [Option("swap-both", HelpText = "Swap payload bytes and halfwords.")]
    public bool SwapBoth { get; set; }

    [Option("include", HelpText = "Include pattern.")]
    public IEnumerable<string>? IncludePatterns { get; set; }

    [Option("exclude", HelpText = "Exclude pattern.")]
    public IEnumerable<string>? ExcludePatterns { get; set; }

    [Option("pattern-file", HelpText = "Read patterns from file.")]
    public string? PatternFile { get; set; }

    [Option("nonmatching", HelpText = "Invert include-pattern selection.")]
    public bool NonMatching { get; set; }

    [Option("strict-platform-compatibility", HelpText = "Throw when metadata cannot be restored.")]
    public bool StrictPlatformCompatibility { get; set; }

    [Option("device-independent-hardlinks", HelpText = "Use device-independent hardlink handling.")]
    public bool DeviceIndependentHardlinks { get; set; }

    [Option('v', "verbose", HelpText = "Verbose output.")]
    public bool Verbose { get; set; }

    [Option('V', "dot", HelpText = "Print dots for progress.")]
    public bool Dot { get; set; }

    [Option("numeric-uid-gid", HelpText = "Show numeric uid/gid.")]
    public bool NumericUidGid { get; set; } = true;

    [Option("non-numeric-uid-gid", HelpText = "Do not show numeric uid/gid.")]
    public bool NonNumericUidGid { get; set; }

    bool IDataSwapOptions.SwapBytes => SwapBytes;

    bool IDataSwapOptions.SwapHalfwords => SwapHalfwords;

    bool IDataSwapOptions.SwapBoth => SwapBoth;
}

[Verb("stdout", HelpText = "Extract archive contents to standard output.")]
internal sealed class StdoutVerbOptions : ICommonArchiveSelectionOptions
{
    [Option('I', "input", HelpText = "Input archive path.")]
    public string? Input { get; set; }

    [Option('F', "file", HelpText = "Archive file path.")]
    public string? File { get; set; }

    [Value(0, MetaName = "archive", HelpText = "Archive path when using positional syntax.")]
    public string? Archive { get; set; }

    [Option('H', "format", HelpText = "Archive format.")]
    public string? Format { get; set; }

    [Option("include", HelpText = "Include pattern.")]
    public IEnumerable<string>? IncludePatterns { get; set; }

    [Option("exclude", HelpText = "Exclude pattern.")]
    public IEnumerable<string>? ExcludePatterns { get; set; }

    [Option("pattern-file", HelpText = "Read patterns from file.")]
    public string? PatternFile { get; set; }

    [Option("nonmatching", HelpText = "Invert include-pattern selection.")]
    public bool NonMatching { get; set; }

    [Option('v', "verbose", HelpText = "Verbose output.")]
    public bool Verbose { get; set; }

    [Option('V', "dot", HelpText = "Print dots for progress.")]
    public bool Dot { get; set; }

    [Option("numeric-uid-gid", HelpText = "Show numeric uid/gid.")]
    public bool NumericUidGid { get; set; } = true;

    [Option("non-numeric-uid-gid", HelpText = "Do not show numeric uid/gid.")]
    public bool NonNumericUidGid { get; set; }

    [Option("reject-absolute", HelpText = "Reject absolute archive paths.")]
    public bool RejectAbsolute { get; set; }

    [Option("swap-bytes", HelpText = "Swap payload bytes.")]
    public bool SwapBytes { get; set; }

    [Option("swap-halfwords", HelpText = "Swap payload halfwords.")]
    public bool SwapHalfwords { get; set; }

    [Option("swap-both", HelpText = "Swap payload bytes and halfwords.")]
    public bool SwapBoth { get; set; }

    [Option("strict-platform-compatibility", HelpText = "Throw when metadata cannot be restored.")]
    public bool StrictPlatformCompatibility { get; set; }

    [Option("device-independent-hardlinks", HelpText = "Use device-independent hardlink handling.")]
    public bool DeviceIndependentHardlinks { get; set; }

    [Option('d', "make-directories", HelpText = "Create missing parent directories.")]
    public bool MakeDirectories { get; set; } = true;

    [Option("no-makedirs", HelpText = "Do not create missing parent directories.")]
    public bool NoMakeDirectories { get; set; }

    [Option('u', "overwrite", HelpText = "Overwrite existing files.")]
    public bool Overwrite { get; set; } = true;

    [Option("no-overwrite", HelpText = "Do not overwrite existing files.")]
    public bool NoOverwrite { get; set; }

    [Option('m', "preserve-modification-time", HelpText = "Preserve modification time.")]
    public bool PreserveModificationTime { get; set; } = true;

    [Option("no-preserve-modification-time", HelpText = "Do not preserve modification time.")]
    public bool NoPreserveModificationTime { get; set; }

    bool IDataSwapOptions.SwapBytes => SwapBytes;

    bool IDataSwapOptions.SwapHalfwords => SwapHalfwords;

    bool IDataSwapOptions.SwapBoth => SwapBoth;
}

[Verb("create", HelpText = "Create an archive from a directory tree.")]
internal sealed class CreateVerbOptions : IDataSwapOptions
{
    [Option('s', "source", HelpText = "Source directory.")]
    public string? Source { get; set; }

    [Value(0, MetaName = "source", HelpText = "Source directory when using positional syntax.")]
    public string? SourceArgument { get; set; }

    [Option('O', "output", HelpText = "Output archive path.")]
    public string? Output { get; set; }

    [Option('F', "file", HelpText = "Archive file path.")]
    public string? File { get; set; }

    [Value(1, MetaName = "output", HelpText = "Output archive path when using positional syntax.")]
    public string? OutputArgument { get; set; }

    [Option('H', "format", HelpText = "Archive format.")]
    public string? Format { get; set; }

    [Option("include", HelpText = "Include pattern.")]
    public IEnumerable<string>? IncludePatterns { get; set; }

    [Option("exclude", HelpText = "Exclude pattern.")]
    public IEnumerable<string>? ExcludePatterns { get; set; }

    [Option("renumber-inodes", HelpText = "Renumber inode values in output.")]
    public bool RenumberInodes { get; set; }

    [Option("ignore-device-numbers", HelpText = "Zero device numbers in output.")]
    public bool IgnoreDeviceNumbers { get; set; }

    [Option("append", HelpText = "Append to an existing archive.")]
    public bool AppendExistingArchive { get; set; }

    [Option("owner", HelpText = "Override owner as uid:gid.")]
    public string? Owner { get; set; }

    [Option("io-size", HelpText = "I/O size in bytes.")]
    public string? IoSize { get; set; }

    [Option("block-size", HelpText = "Block size in 512-byte units.")]
    public string? BlockSize { get; set; }

    [Option("pad-to-block-boundary", HelpText = "Pad archive output to block boundary.")]
    public bool PadToBlockBoundary { get; set; }

    [Option("null", HelpText = "Use NUL-terminated file list input.")]
    public bool NullTerminatedInput { get; set; }

    [Option("nonmatching", HelpText = "Invert include-pattern selection.")]
    public bool NonMatching { get; set; }

    [Option("pattern-file", HelpText = "Read patterns from file.")]
    public string? PatternFile { get; set; }

    [Option("dereference-symlinks", HelpText = "Dereference symbolic links while creating.")]
    public bool DereferenceSymlinks { get; set; }

    [Option("file-list", HelpText = "Read file paths from an external list file.")]
    public string? FileList { get; set; }

    [Option("swap-bytes", HelpText = "Swap payload bytes.")]
    public bool SwapBytes { get; set; }

    [Option("swap-halfwords", HelpText = "Swap payload halfwords.")]
    public bool SwapHalfwords { get; set; }

    [Option("swap-both", HelpText = "Swap payload bytes and halfwords.")]
    public bool SwapBoth { get; set; }

    bool IDataSwapOptions.SwapBytes => SwapBytes;

    bool IDataSwapOptions.SwapHalfwords => SwapHalfwords;

    bool IDataSwapOptions.SwapBoth => SwapBoth;
}

[Verb("copy-pass", HelpText = "Copy files from one directory tree to another without archiving.")]
internal sealed class CopyPassVerbOptions : ICommonArchiveSelectionOptions
{
    [Option('s', "source", HelpText = "Source directory.")]
    public string? Source { get; set; }

    [Value(0, MetaName = "source", HelpText = "Source directory when using positional syntax.")]
    public string? SourceArgument { get; set; }

    [Option('D', "destination", HelpText = "Destination directory.")]
    public string? Destination { get; set; }

    [Value(1, MetaName = "destination", HelpText = "Destination directory when using positional syntax.")]
    public string? DestinationArgument { get; set; }

    [Option("dereference-symlinks", HelpText = "Dereference symbolic links while copying.")]
    public bool DereferenceSymlinks { get; set; }

    [Option("include", HelpText = "Include pattern.")]
    public IEnumerable<string>? IncludePatterns { get; set; }

    [Option("exclude", HelpText = "Exclude pattern.")]
    public IEnumerable<string>? ExcludePatterns { get; set; }

    [Option("pattern-file", HelpText = "Read patterns from file.")]
    public string? PatternFile { get; set; }

    [Option("nonmatching", HelpText = "Invert include-pattern selection.")]
    public bool NonMatching { get; set; }

    [Option("strict-platform-compatibility", HelpText = "Throw when metadata cannot be restored.")]
    public bool StrictPlatformCompatibility { get; set; }

    [Option("device-independent-hardlinks", HelpText = "Use device-independent hardlink handling.")]
    public bool DeviceIndependentHardlinks { get; set; }

    [Option("reject-absolute", HelpText = "Reject absolute archive paths.")]
    public bool RejectAbsolute { get; set; }

    [Option("swap-bytes", HelpText = "Swap payload bytes.")]
    public bool SwapBytes { get; set; }

    [Option("swap-halfwords", HelpText = "Swap payload halfwords.")]
    public bool SwapHalfwords { get; set; }

    [Option("swap-both", HelpText = "Swap payload bytes and halfwords.")]
    public bool SwapBoth { get; set; }

    [Option('d', "make-directories", HelpText = "Create missing parent directories.")]
    public bool MakeDirectories { get; set; } = true;

    [Option("no-makedirs", HelpText = "Do not create missing parent directories.")]
    public bool NoMakeDirectories { get; set; }

    [Option('u', "overwrite", HelpText = "Overwrite existing files.")]
    public bool Overwrite { get; set; } = true;

    [Option("no-overwrite", HelpText = "Do not overwrite existing files.")]
    public bool NoOverwrite { get; set; }

    [Option('m', "preserve-modification-time", HelpText = "Preserve modification time.")]
    public bool PreserveModificationTime { get; set; } = true;

    [Option("no-preserve-modification-time", HelpText = "Do not preserve modification time.")]
    public bool NoPreserveModificationTime { get; set; }

    bool IDataSwapOptions.SwapBytes => SwapBytes;

    bool IDataSwapOptions.SwapHalfwords => SwapHalfwords;

    bool IDataSwapOptions.SwapBoth => SwapBoth;
}