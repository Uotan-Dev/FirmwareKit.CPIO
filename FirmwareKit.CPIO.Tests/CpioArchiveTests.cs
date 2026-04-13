using FirmwareKit.CPIO.Creation;
using FirmwareKit.CPIO.Extraction;
using FirmwareKit.CPIO.Model;
using System.Formats.Tar;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace FirmwareKit.CPIO.Tests;

public sealed class CpioArchiveTests
{
    private static readonly Lazy<TestDataset> Dataset = new(() => TestDataset.Load());

    [Theory]
    [InlineData(ArchiveFormat.Binary, "bin")]
    [InlineData(ArchiveFormat.OldAscii, "odc")]
    [InlineData(ArchiveFormat.NewAscii, "newc")]
    [InlineData(ArchiveFormat.CrcAscii, "crc")]
    [InlineData(ArchiveFormat.Tar, "tar")]
    [InlineData(ArchiveFormat.Ustar, "ustar")]
    [InlineData(ArchiveFormat.HpBinary, "hpbin")]
    [InlineData(ArchiveFormat.HpOldAscii, "hpodc")]
    public void ReadAll_ScriptGeneratedArchives_MatchesManifest(ArchiveFormat format, string key)
    {
        var sut = new CpioArchive();
        using var stream = new MemoryStream(Dataset.Value.ReadArchiveBytes(key));

        var entries = sut.ReadAll(stream, format);
        var actual = BuildRegularFileManifest(entries);
        var expected = Dataset.Value.ReadManifest(key);

        Assert.Equal(expected.Count, actual.Count);
        foreach (var (path, hash) in expected)
        {
            Assert.True(actual.TryGetValue(path, out var actualHash), $"Missing file in parsed entries: {path}");
            Assert.Equal(hash, actualHash);
        }
    }

    [Theory]
    [InlineData(ArchiveFormat.Binary, "bin")]
    [InlineData(ArchiveFormat.OldAscii, "odc")]
    [InlineData(ArchiveFormat.NewAscii, "newc")]
    [InlineData(ArchiveFormat.CrcAscii, "crc")]
    [InlineData(ArchiveFormat.Tar, "tar")]
    [InlineData(ArchiveFormat.Ustar, "ustar")]
    [InlineData(ArchiveFormat.HpBinary, "hpbin")]
    [InlineData(ArchiveFormat.HpOldAscii, "hpodc")]
    public void ReadAll_ScriptGeneratedArchives_PreservesStructure(ArchiveFormat format, string key)
    {
        var sut = new CpioArchive();
        using var stream = new MemoryStream(Dataset.Value.ReadArchiveBytes(key));

        var entries = sut.ReadAll(stream, format);

        Assert.Contains(entries, e => NormalizePath(e.Name) == "dirA" && e.Metadata.FileType == CpioFileType.Directory);
        Assert.Contains(entries, e => NormalizePath(e.Name) == "dirB/sub" && e.Metadata.FileType == CpioFileType.Directory);
        Assert.Contains(entries, e => NormalizePath(e.Name) == "hello.symlink" && e.Metadata.FileType == CpioFileType.SymbolicLink);
    }

    [Theory]
    [InlineData(ArchiveFormat.NewAscii, "newc")]
    [InlineData(ArchiveFormat.CrcAscii, "crc")]
    public void ReadAll_NewcCrc_ScriptGeneratedArchives_RestoresHardlinkSemantics(ArchiveFormat format, string key)
    {
        var sut = new CpioArchive();
        using var stream = new MemoryStream(Dataset.Value.ReadArchiveBytes(key));

        var entries = sut.ReadAll(stream, format);

        var hardlink = Assert.Single(entries, e => NormalizePath(e.Name) == "hello.hardlink");
        Assert.Equal(CpioFileType.HardLink, hardlink.Metadata.FileType);
        Assert.Equal("hello.txt", hardlink.LinkName);
    }

    [Theory]
    [InlineData(ArchiveFormat.Binary)]
    [InlineData(ArchiveFormat.OldAscii)]
    [InlineData(ArchiveFormat.NewAscii)]
    [InlineData(ArchiveFormat.CrcAscii)]
    [InlineData(ArchiveFormat.Tar)]
    [InlineData(ArchiveFormat.Ustar)]
    [InlineData(ArchiveFormat.HpBinary)]
    [InlineData(ArchiveFormat.HpOldAscii)]
    public void SaveAll_FromFixtures_MatchesBaselineManifest(ArchiveFormat format)
    {
        var sut = new CpioArchive();
        var fixtureEntries = Dataset.Value.BuildFixtureEntries();

        using var stream = new MemoryStream();
        sut.SaveAll(stream, fixtureEntries, format);
        stream.Position = 0;

        var parsed = sut.ReadAll(stream, format);
        var actual = BuildRegularFileManifest(parsed);
        var expected = Dataset.Value.ReadBaselineManifest();

        Assert.Equal(expected.Count, actual.Count);
        foreach (var (path, hash) in expected)
        {
            Assert.True(actual.TryGetValue(path, out var actualHash), $"Missing file after write/read roundtrip: {path}");
            Assert.Equal(hash, actualHash);
        }
    }

    [Theory]
    [InlineData(ArchiveFormat.Binary, "bin")]
    [InlineData(ArchiveFormat.OldAscii, "odc")]
    [InlineData(ArchiveFormat.NewAscii, "newc")]
    [InlineData(ArchiveFormat.CrcAscii, "crc")]
    [InlineData(ArchiveFormat.HpBinary, "hpbin")]
    [InlineData(ArchiveFormat.HpOldAscii, "hpodc")]
    public void SaveAll_FromFixtures_MatchesScriptArchiveStructureProjection(ArchiveFormat format, string key)
    {
        var sut = new CpioArchive();
        var fixtureEntries = Dataset.Value.BuildFixtureEntries();

        using var original = new MemoryStream(Dataset.Value.ReadArchiveBytes(key));
        var originalEntries = sut.ReadAll(original, format);

        using var generated = new MemoryStream();
        sut.SaveAll(generated, fixtureEntries, format);
        generated.Position = 0;
        var generatedEntries = sut.ReadAll(generated, format);

        var expected = BuildStructureProjection(originalEntries, format)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();
        var actual = BuildStructureProjection(generatedEntries, format)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(ArchiveFormat.Binary, "bin")]
    [InlineData(ArchiveFormat.OldAscii, "odc")]
    [InlineData(ArchiveFormat.NewAscii, "newc")]
    [InlineData(ArchiveFormat.CrcAscii, "crc")]
    [InlineData(ArchiveFormat.HpBinary, "hpbin")]
    [InlineData(ArchiveFormat.HpOldAscii, "hpodc")]
    public void SaveAll_FromFixtures_RawHeaderProjection_AlignsWithScriptArchive(ArchiveFormat format, string key)
    {
        var sut = new CpioArchive();
        var fixtureEntries = Dataset.Value.BuildFixtureEntries();

        var expectedRaw = ParseRawCpioHeaders(Dataset.Value.ReadArchiveBytes(key), format);

        using var generated = new MemoryStream();
        sut.SaveAll(generated, fixtureEntries, format);
        var actualRaw = ParseRawCpioHeaders(generated.ToArray(), format);

        var expectedProjection = BuildRawHeaderProjection(expectedRaw)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();
        var actualProjection = BuildRawHeaderProjection(actualRaw)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(expectedProjection, actualProjection);
    }

    [Fact]
    public void SaveAll_Newc_MultiHardlink_WritesDeferredDataLikeGnu()
    {
        var sut = new CpioArchive();
        var entries = new[]
        {
            new ArchiveEntry
            {
                Name = "hello.hardlink",
                Data = Encoding.UTF8.GetBytes("hello cpio\n"),
                Metadata = new ArchiveEntryMetadata
                {
                    Inode = 777,
                    DeviceMajor = 1,
                    DeviceMinor = 1,
                    Mode = 0x81A4,
                    UserId = 0,
                    GroupId = 0,
                    LinkCount = 2,
                    ModificationTimeUnixSeconds = 1,
                    FileType = CpioFileType.Regular,
                    UnixPermissions = 0x1A4,
                },
            },
            new ArchiveEntry
            {
                Name = "hello.txt",
                Data = Encoding.UTF8.GetBytes("hello cpio\n"),
                Metadata = new ArchiveEntryMetadata
                {
                    Inode = 777,
                    DeviceMajor = 1,
                    DeviceMinor = 1,
                    Mode = 0x81A4,
                    UserId = 0,
                    GroupId = 0,
                    LinkCount = 2,
                    ModificationTimeUnixSeconds = 1,
                    FileType = CpioFileType.Regular,
                    UnixPermissions = 0x1A4,
                },
            },
        };

        using var stream = new MemoryStream();
        sut.SaveAll(stream, entries, ArchiveFormat.NewAscii);
        stream.Position = 0;

        var parsed = sut.ReadAll(stream, ArchiveFormat.NewAscii);
        var map = BuildRegularFileManifest(parsed);
        var hash = ComputeSha256Hex(Encoding.UTF8.GetBytes("hello cpio\n"));

        Assert.Equal(hash, map["hello.hardlink"]);
        Assert.Equal(hash, map["hello.txt"]);
        Assert.Contains(parsed, e => e.Name == "hello.hardlink" && e.Metadata.FileType == CpioFileType.HardLink);
    }

    [Theory]
    [InlineData(ArchiveFormat.NewAscii)]
    [InlineData(ArchiveFormat.CrcAscii)]
    [InlineData(ArchiveFormat.OldAscii)]
    [InlineData(ArchiveFormat.HpOldAscii)]
    [InlineData(ArchiveFormat.Binary)]
    [InlineData(ArchiveFormat.HpBinary)]
    [InlineData(ArchiveFormat.Tar)]
    [InlineData(ArchiveFormat.Ustar)]
    public void SaveAll_RoundTrip_AllFormats(ArchiveFormat format)
    {
        var input = new[]
        {
            new ArchiveEntry
            {
                Name = "hello.txt",
                Data = Encoding.UTF8.GetBytes("abc"),
                Metadata = new ArchiveEntryMetadata
                {
                    Inode = 42,
                    Mode = 0x81A4,
                    UserId = 1000,
                    GroupId = 1000,
                    LinkCount = 1,
                    ModificationTimeUnixSeconds = 1,
                    FileType = CpioFileType.Regular,
                    UnixPermissions = 0x1A4,
                },
            },
        };

        using var stream = new MemoryStream();
        var sut = new CpioArchive();

        sut.SaveAll(stream, input, format);
        stream.Position = 0;

        var output = sut.ReadAll(stream, format);

        var entry = Assert.Single(output);
        Assert.Equal("hello.txt", entry.Name);
        Assert.Equal("abc", Encoding.UTF8.GetString(entry.Data));
    }

    [Fact]
    public void SaveAll_WithSelectionAndRename_AppliesTransformPipeline()
    {
        var sut = new CpioArchive();
        var input = new[]
        {
            BuildRegularEntry("hello.txt", "h"),
            BuildRegularEntry("logs/a.log", "l"),
            BuildRegularEntry("dir/keep.txt", "k"),
        };

        using var stream = new MemoryStream();
        sut.SaveAll(
            stream,
            input,
            ArchiveFormat.NewAscii,
            new FirmwareKit.CPIO.Writing.WriteOptions
            {
                IncludePatterns = new[] { "*.txt" },
                ExcludePatterns = new[] { "dir/*" },
                RenameMap = new Dictionary<string, string>
                {
                    ["hello.txt"] = "renamed/hello.txt",
                },
            });

        stream.Position = 0;
        var output = sut.ReadAll(stream, ArchiveFormat.NewAscii);

        var names = output.Select(e => e.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "renamed/hello.txt" }, names);
    }

    [Fact]
    public void SaveAll_WithRenumberInodesAndIgnoreDeviceNumbers_NormalizesMetadata()
    {
        var sut = new CpioArchive();
        var input = new[]
        {
            new ArchiveEntry
            {
                Name = "a.txt",
                Data = Encoding.UTF8.GetBytes("a"),
                Metadata = new ArchiveEntryMetadata
                {
                    Inode = 101,
                    DeviceMajor = 7,
                    DeviceMinor = 8,
                    Mode = 0x81A4,
                    LinkCount = 1,
                    FileType = CpioFileType.Regular,
                    UnixPermissions = 0x1A4,
                },
            },
            new ArchiveEntry
            {
                Name = "b.txt",
                Data = Encoding.UTF8.GetBytes("b"),
                Metadata = new ArchiveEntryMetadata
                {
                    Inode = 202,
                    DeviceMajor = 9,
                    DeviceMinor = 10,
                    Mode = 0x81A4,
                    LinkCount = 1,
                    FileType = CpioFileType.Regular,
                    UnixPermissions = 0x1A4,
                },
            },
        };

        using var stream = new MemoryStream();
        sut.SaveAll(
            stream,
            input,
            ArchiveFormat.NewAscii,
            new FirmwareKit.CPIO.Writing.WriteOptions
            {
                RenumberInodes = true,
                IgnoreDeviceNumbers = true,
            });

        stream.Position = 0;
        var output = sut.ReadAll(stream, ArchiveFormat.NewAscii)
            .OrderBy(e => e.Name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal((ulong)1, output[0].Metadata.Inode);
        Assert.Equal((ulong)2, output[1].Metadata.Inode);
        Assert.All(output, e =>
        {
            Assert.Equal(0U, e.Metadata.DeviceMajor);
            Assert.Equal(0U, e.Metadata.DeviceMinor);
        });
    }

    [Fact]
    public void SaveAll_AppendExistingArchive_NewAscii_RewritesMergedArchive()
    {
        var sut = new CpioArchive();

        using var stream = new MemoryStream();
        sut.SaveAll(
            stream,
            new[] { BuildRegularEntry("first.txt", "1") },
            ArchiveFormat.NewAscii);

        sut.SaveAll(
            stream,
            new[] { BuildRegularEntry("second.txt", "2") },
            ArchiveFormat.NewAscii,
            new FirmwareKit.CPIO.Writing.WriteOptions
            {
                AppendExistingArchive = true,
            });

        stream.Position = 0;
        var entries = sut.ReadAll(stream, ArchiveFormat.NewAscii);

        Assert.Contains(entries, e => e.Name == "first.txt" && Encoding.UTF8.GetString(e.Data) == "1");
        Assert.Contains(entries, e => e.Name == "second.txt" && Encoding.UTF8.GetString(e.Data) == "2");
    }

    [Fact]
    public void SaveAll_AppendExistingArchive_Tar_RewritesMergedArchive()
    {
        var sut = new CpioArchive();

        using var stream = new MemoryStream();
        sut.SaveAll(
            stream,
            new[] { BuildRegularEntry("first.txt", "1") },
            ArchiveFormat.Tar);

        sut.SaveAll(
            stream,
            new[] { BuildRegularEntry("second.txt", "2") },
            ArchiveFormat.Tar,
            new FirmwareKit.CPIO.Writing.WriteOptions
            {
                AppendExistingArchive = true,
            });

        stream.Position = 0;
        var entries = sut.ReadAll(stream, ArchiveFormat.Tar);

        Assert.Contains(entries, e => e.Name == "first.txt" && Encoding.UTF8.GetString(e.Data) == "1");
        Assert.Contains(entries, e => e.Name == "second.txt" && Encoding.UTF8.GetString(e.Data) == "2");
    }

    [Fact]
    public void DetectFormat_Newc_ReturnsNewAscii()
    {
        using var archive = BuildNewcArchive(("hello.txt", "abc"));
        var sut = new CpioArchive();

        var format = sut.DetectFormat(archive);

        Assert.Equal(ArchiveFormat.NewAscii, format);
    }

    [Fact]
    public void ReadAll_Newc_ReadsEntryContent()
    {
        using var archive = BuildNewcArchive(("hello.txt", "abc"));
        var sut = new CpioArchive();

        var entries = sut.ReadAll(archive);

        var entry = Assert.Single(entries);
        Assert.Equal("hello.txt", entry.Name);
        Assert.Equal("abc", Encoding.UTF8.GetString(entry.Data));
        Assert.Equal(CpioFileType.Regular, entry.Metadata.FileType);
    }

    [Fact]
    public void ListEntries_NewAscii_ReturnsLightweightSummaries()
    {
        var sut = new CpioArchive();
        using var stream = new MemoryStream();

        sut.SaveAll(stream, new[] { BuildRegularEntry("hello.txt", "abc") }, ArchiveFormat.NewAscii);
        stream.Position = 0;

        var summaries = sut.ListEntries(stream, ArchiveFormat.NewAscii);

        var summary = Assert.Single(summaries);
        Assert.Equal("hello.txt", summary.Name);
        Assert.Equal(3, summary.DataLength);
        Assert.Equal(CpioFileType.Regular, summary.Metadata.FileType);
    }

    [Fact]
    public void VerifyArchive_CrcAscii_DetectsCorruption()
    {
        var sut = new CpioArchive();
        using var stream = new MemoryStream();

        sut.SaveAll(stream, new[] { BuildRegularEntry("crc.txt", "payload") }, ArchiveFormat.CrcAscii);

        var bytes = stream.ToArray();
        var payloadBytes = Encoding.UTF8.GetBytes("payload");
        var payloadIndex = FindSequence(bytes, payloadBytes);
        Assert.True(payloadIndex >= 0);

        bytes[payloadIndex] ^= 0xFF;
        using var corrupted = new MemoryStream(bytes);

        Assert.Throws<InvalidDataException>(() => sut.VerifyArchive(corrupted, ArchiveFormat.CrcAscii));
    }

    [Fact]
    public void ReadEntries_Newc_IsLazyAndDoesNotReadWholeArchiveUpfront()
    {
        using var archive = BuildNewcArchive(("a.txt", "a"), ("b.txt", "b"));
        var sut = new CpioArchive();

        var iterator = sut.ReadEntries(archive, ArchiveFormat.NewAscii);
        using var enumerator = iterator.GetEnumerator();

        Assert.True(enumerator.MoveNext());
        Assert.Equal("a.txt", enumerator.Current.Name);
        Assert.True(archive.Position < archive.Length);
    }

    [Fact]
    public void ReadEntries_Newc_ParityWithReadAll()
    {
        using var archive = BuildNewcArchive(("a.txt", "a"), ("b.txt", "b"));
        var sut = new CpioArchive();

        var streamed = sut.ReadEntries(archive, ArchiveFormat.NewAscii).ToList();
        archive.Position = 0;
        var buffered = sut.ReadAll(archive, ArchiveFormat.NewAscii);

        Assert.Equal(buffered.Count, streamed.Count);
        for (var i = 0; i < buffered.Count; i++)
        {
            Assert.Equal(buffered[i].Name, streamed[i].Name);
            Assert.Equal(buffered[i].Metadata.FileType, streamed[i].Metadata.FileType);
            Assert.Equal(buffered[i].LinkName, streamed[i].LinkName);
            Assert.Equal(buffered[i].Data, streamed[i].Data);
        }
    }

    [Fact]
    public async Task ReadEntriesAsync_Newc_ParityWithReadAll()
    {
        using var archive = BuildNewcArchive(("a.txt", "a"), ("b.txt", "b"));
        var sut = new CpioArchive();

        var asyncEntries = new List<ArchiveEntry>();
        await foreach (var entry in sut.ReadEntriesAsync(archive, ArchiveFormat.NewAscii))
        {
            asyncEntries.Add(entry);
        }

        archive.Position = 0;
        var syncEntries = sut.ReadAll(archive, ArchiveFormat.NewAscii);

        Assert.Equal(syncEntries.Count, asyncEntries.Count);
        for (var i = 0; i < syncEntries.Count; i++)
        {
            Assert.Equal(syncEntries[i].Name, asyncEntries[i].Name);
            Assert.Equal(syncEntries[i].Data, asyncEntries[i].Data);
            Assert.Equal(syncEntries[i].Metadata.FileType, asyncEntries[i].Metadata.FileType);
        }
    }

    [Fact]
    public void ReadAll_Ustar_ReadsEntryContent()
    {
        using var stream = new MemoryStream();
        using (var writer = new TarWriter(stream, TarEntryFormat.Ustar, leaveOpen: true))
        {
            var entry = new PaxTarEntry(TarEntryType.RegularFile, "docs/readme.txt")
            {
                DataStream = new MemoryStream(Encoding.UTF8.GetBytes("gnu")),
                Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            };
            writer.WriteEntry(entry);
        }

        stream.Position = 0;
        var sut = new CpioArchive();
        var entries = sut.ReadAll(stream, ArchiveFormat.Ustar);

        var tarEntry = Assert.Single(entries);
        Assert.Equal("docs/readme.txt", tarEntry.Name);
        Assert.Equal("gnu", Encoding.UTF8.GetString(tarEntry.Data));
    }

    [Fact]
    public void ReadAll_PaxTar_MapsXattrsToMetadata()
    {
        using var stream = new MemoryStream();
        using (var writer = new TarWriter(stream, TarEntryFormat.Pax, leaveOpen: true))
        {
            var entry = new PaxTarEntry(
                TarEntryType.RegularFile,
                "xattr.txt",
                new Dictionary<string, string>
                {
                    ["SCHILY.xattr.user.demo"] = "value",
                })
            {
                DataStream = new MemoryStream(Encoding.UTF8.GetBytes("x")),
                Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            };
            writer.WriteEntry(entry);
        }

        stream.Position = 0;
        var sut = new CpioArchive();
        var entries = sut.ReadAll(stream, ArchiveFormat.Tar);

        var parsed = Assert.Single(entries);
        Assert.True(parsed.Metadata.ExtendedAttributes.TryGetValue("user.demo", out var valueBytes));
        Assert.Equal("value", Encoding.UTF8.GetString(valueBytes!));
    }

    [Fact]
    public void SaveAll_Tar_RoundTrip_PreservesXattrs()
    {
        var sut = new CpioArchive();
        var input = new[]
        {
            new ArchiveEntry
            {
                Name = "xattr.txt",
                Data = Encoding.UTF8.GetBytes("payload"),
                Metadata = new ArchiveEntryMetadata
                {
                    Mode = 0x81A4,
                    LinkCount = 1,
                    FileType = CpioFileType.Regular,
                    UnixPermissions = 0x1A4,
                    ExtendedAttributes = new Dictionary<string, byte[]>
                    {
                        ["user.demo"] = Encoding.UTF8.GetBytes("value"),
                    },
                },
            },
        };

        using var stream = new MemoryStream();
        sut.SaveAll(stream, input, ArchiveFormat.Tar);
        stream.Position = 0;

        var output = sut.ReadAll(stream, ArchiveFormat.Tar);
        var parsed = Assert.Single(output);
        Assert.True(parsed.Metadata.ExtendedAttributes.TryGetValue("user.demo", out var valueBytes));
        Assert.Equal("value", Encoding.UTF8.GetString(valueBytes!));
    }

    [Fact]
    public void CopyPass_CopiesSourceTreeToDestination()
    {
        var sourceRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-copy-pass-src", Guid.NewGuid().ToString("N"));
        var destinationRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-copy-pass-dst", Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(sourceRoot);
            Directory.CreateDirectory(Path.Combine(sourceRoot, "dirA", "nested"));
            File.WriteAllText(Path.Combine(sourceRoot, "hello.txt"), "hello");
            File.WriteAllText(Path.Combine(sourceRoot, "dirA", "nested", "note.txt"), "note");

            var sut = new CpioArchive();
            sut.CopyPass(sourceRoot, destinationRoot);

            Assert.Equal("hello", File.ReadAllText(Path.Combine(destinationRoot, "hello.txt")));
            Assert.Equal("note", File.ReadAllText(Path.Combine(destinationRoot, "dirA", "nested", "note.txt")));
        }
        finally
        {
            if (Directory.Exists(sourceRoot))
            {
                Directory.Delete(sourceRoot, recursive: true);
            }

            if (Directory.Exists(destinationRoot))
            {
                Directory.Delete(destinationRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void SaveAll_WithOwnerOverride_WritesOverriddenUidGid()
    {
        var sut = new CpioArchive();
        var input = new[] { BuildRegularEntry("owner.txt", "v") };

        using var stream = new MemoryStream();
        sut.SaveAll(
            stream,
            input,
            ArchiveFormat.NewAscii,
            new FirmwareKit.CPIO.Writing.WriteOptions
            {
                OwnerUserId = 100U,
                OwnerGroupId = 200U,
            });

        stream.Position = 0;
        var output = sut.ReadAll(stream, ArchiveFormat.NewAscii);
        var entry = Assert.Single(output);
        Assert.Equal(100U, entry.Metadata.UserId);
        Assert.Equal(200U, entry.Metadata.GroupId);
    }

    [Fact]
    public void SaveFromFileList_WithPatterns_SelectsMatchingPaths()
    {
        var sourceRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-filelist-src", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(sourceRoot);
            File.WriteAllText(Path.Combine(sourceRoot, "a.txt"), "A");
            File.WriteAllText(Path.Combine(sourceRoot, "b.bin"), "B");

            using var archive = new MemoryStream();
            using var fileList = new MemoryStream(Encoding.UTF8.GetBytes("a.txt\nb.bin\n"));
            var sut = new CpioArchive();
            sut.SaveFromFileList(
                archive,
                sourceRoot,
                fileList,
                ArchiveFormat.NewAscii,
                new FileListOptions
                {
                    Patterns = new[] { "*.txt" },
                });

            archive.Position = 0;
            var entries = sut.ReadAll(archive, ArchiveFormat.NewAscii);
            var names = entries.Select(e => e.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            Assert.Equal(new[] { "a.txt" }, names);
        }
        finally
        {
            if (Directory.Exists(sourceRoot))
            {
                Directory.Delete(sourceRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToStream_WithPatterns_WritesMatchedPayloads()
    {
        var sut = new CpioArchive();
        var input = new[]
        {
            BuildRegularEntry("a.txt", "A"),
            BuildRegularEntry("b.txt", "B"),
        };

        using var archive = new MemoryStream();
        sut.SaveAll(archive, input, ArchiveFormat.NewAscii);
        archive.Position = 0;

        using var output = new MemoryStream();
        sut.ExtractToStream(archive, output, new[] { "a.*" }, nonMatching: false, ArchiveFormat.NewAscii);
        Assert.Equal("A", Encoding.UTF8.GetString(output.ToArray()));
    }

    [Fact]
    public void ListEntriesDetailed_ReturnsUnixLikeLines()
    {
        var sut = new CpioArchive();
        using var archive = new MemoryStream();
        sut.SaveAll(archive, new[] { BuildRegularEntry("detail.txt", "x") }, ArchiveFormat.NewAscii);
        archive.Position = 0;

        var lines = sut.ListEntriesDetailed(archive, ArchiveFormat.NewAscii);
        var line = Assert.Single(lines);
        Assert.Contains("detail.txt", line, StringComparison.Ordinal);
        Assert.StartsWith("-", line, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadAllFromVolumes_ParsesSplitArchive()
    {
        var sut = new CpioArchive();
        using var archive = new MemoryStream();
        sut.SaveAll(archive, new[] { BuildRegularEntry("vol.txt", "v") }, ArchiveFormat.NewAscii);

        var bytes = archive.ToArray();
        var split = bytes.Length / 2;
        var volumes = new[]
        {
            new MemoryStream(bytes[..split]),
            new MemoryStream(bytes[split..]),
        };

        var output = sut.ReadAllFromVolumes(volumes, ArchiveFormat.NewAscii);
        var entry = Assert.Single(output);
        Assert.Equal("vol.txt", entry.Name);
    }

    [Fact]
    public void ReadAllFromVolumes_InvokesVolumeChangedCallbackPerVolume()
    {
        var sut = new CpioArchive();
        using var archive = new MemoryStream();
        sut.SaveAll(archive, new[] { BuildRegularEntry("vol-cb.txt", "v") }, ArchiveFormat.NewAscii);

        var bytes = archive.ToArray();
        var split = bytes.Length / 3;
        var volumes = new[]
        {
            new MemoryStream(bytes[..split]),
            new MemoryStream(bytes[split..(split * 2)]),
            new MemoryStream(bytes[(split * 2)..]),
        };

        var switched = new List<int>();
        var output = sut.ReadAllFromVolumes(volumes, ArchiveFormat.NewAscii, i => switched.Add(i));

        Assert.Equal("vol-cb.txt", Assert.Single(output).Name);
        Assert.Equal(new[] { 1, 2, 3 }, switched);
    }

    [Fact]
    public void ReadAllFromProvider_UsesFactoryStream()
    {
        var sut = new CpioArchive();
        using var archive = new MemoryStream();
        sut.SaveAll(archive, new[] { BuildRegularEntry("provider.txt", "p") }, ArchiveFormat.NewAscii);
        var bytes = archive.ToArray();

        var output = sut.ReadAllFromProvider(() => new MemoryStream(bytes), ArchiveFormat.NewAscii);
        Assert.Equal("provider.txt", Assert.Single(output).Name);
    }

    [Fact]
    public void SaveAndRead_WithIoOptions_RoundTrips()
    {
        var sut = new CpioArchive();
        using var archive = new MemoryStream();
        var io = new ArchiveIoOptions
        {
            IoSizeBytes = 4096,
        };

        sut.SaveAllWithIoOptions(archive, new[] { BuildRegularEntry("io.txt", "io") }, ArchiveFormat.NewAscii, null, io);
        archive.Position = 0;
        var output = sut.ReadAllWithIoOptions(archive, ArchiveFormat.NewAscii, io);
        Assert.Equal("io.txt", Assert.Single(output).Name);
    }

    [Fact]
    public void SaveAllWithIoOptions_WithPadToBlockBoundary_PadsOutputLength()
    {
        var sut = new CpioArchive();
        using var archive = new MemoryStream();
        var io = new ArchiveIoOptions
        {
            IoSizeBytes = 512,
            PadToBlockBoundary = true,
        };

        sut.SaveAllWithIoOptions(archive, new[] { BuildRegularEntry("pad.txt", "pad") }, ArchiveFormat.NewAscii, null, io);
        Assert.Equal(0, archive.Length % 512);
    }

    [Fact]
    public void SaveAllMultiVolume_StreamedWriter_EmitsMultipleVolumesAndRoundTrips()
    {
        var sut = new CpioArchive();
        var input = Enumerable.Range(0, 6)
            .Select(i => BuildRegularEntry($"file-{i}.txt", new string('x', 128)))
            .ToArray();

        var volumes = new Dictionary<int, MemoryStream>();
        sut.SaveAllMultiVolume(
            input,
            ArchiveFormat.NewAscii,
            index =>
            {
                var ms = new MemoryStream();
                volumes[index] = ms;
                return ms;
            },
            maxVolumeSizeBytes: 256);

        Assert.True(volumes.Count > 1);

        var ordered = volumes.OrderBy(kv => kv.Key).Select(kv => new MemoryStream(kv.Value.ToArray())).Cast<Stream>().ToArray();
        var output = sut.ReadAllFromVolumes(ordered, ArchiveFormat.NewAscii);
        Assert.Equal(input.Length, output.Count);
    }

    [Fact]
    public void SaveAllMultiVolume_InvokesVolumeCompletedCallback()
    {
        var sut = new CpioArchive();
        var input = Enumerable.Range(0, 5)
            .Select(i => BuildRegularEntry($"cb-{i}.txt", new string('y', 128)))
            .ToArray();

        var volumes = new Dictionary<int, MemoryStream>();
        var completed = new List<int>();

        sut.SaveAllMultiVolume(
            input,
            ArchiveFormat.NewAscii,
            index =>
            {
                var ms = new MemoryStream();
                volumes[index] = ms;
                return ms;
            },
            maxVolumeSizeBytes: 256,
            onVolumeCompleted: index => completed.Add(index));

        Assert.True(volumes.Count > 1);
        Assert.Equal(volumes.Keys.OrderBy(i => i).ToArray(), completed.OrderBy(i => i).ToArray());
    }

    [Fact]
    public void ReadAll_NonSeekableWithoutFormatHint_ThrowsHelpfulMessage()
    {
        var sut = new CpioArchive();
        using var archive = new MemoryStream();
        sut.SaveAll(archive, new[] { BuildRegularEntry("nonseekable.txt", "x") }, ArchiveFormat.NewAscii);
        archive.Position = 0;

        using var nonSeekable = new NonSeekableReadStream(archive.ToArray());
        var ex = Assert.Throws<NotSupportedException>(() => sut.ReadAll(nonSeekable));
        Assert.Contains("Format hint is required", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadAllFromLocation_RemoteLocation_UsesRemoteOpener()
    {
        var sut = new CpioArchive();
        using var generated = new MemoryStream();
        sut.SaveAll(generated, new[] { BuildRegularEntry("remote.txt", "r") }, ArchiveFormat.NewAscii);
        var payload = generated.ToArray();

        var called = false;
        var entries = sut.ReadAllFromLocation(
            "host:archive.cpio",
            FileAccess.Read,
            ArchiveFormat.NewAscii,
            new ArchiveLocationOptions
            {
                OpenRemoteStream = (host, path, access) =>
                {
                    called = true;
                    Assert.Equal("host", host);
                    Assert.Equal("archive.cpio", path);
                    Assert.Equal(FileAccess.Read, access);
                    return new MemoryStream(payload);
                },
            });

        Assert.True(called);
        Assert.Equal("remote.txt", Assert.Single(entries).Name);
    }

    [Fact]
    public void ExtractToStream_WithOptions_UsesPatternFileAndWritesProgress()
    {
        var sut = new CpioArchive();
        var input = new[]
        {
            BuildRegularEntry("a.txt", "A"),
            BuildRegularEntry("b.txt", "B"),
        };

        using var archive = new MemoryStream();
        sut.SaveAll(archive, input, ArchiveFormat.NewAscii);
        archive.Position = 0;

        var patternFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(patternFile, "b.*\n");

            using var output = new MemoryStream();
            using var progress = new StringWriter();
            sut.ExtractToStream(
                archive,
                output,
                new ExtractToStreamOptions
                {
                    PatternFilePath = patternFile,
                    Dot = true,
                    Verbose = true,
                    ProgressWriter = progress,
                },
                ArchiveFormat.NewAscii);

            Assert.Equal("B", Encoding.UTF8.GetString(output.ToArray()));
            Assert.Contains("b.txt", progress.ToString(), StringComparison.Ordinal);
            Assert.Contains(".", progress.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(patternFile);
        }
    }

    private static MemoryStream BuildNewcArchive(params (string Name, string Content)[] files)
    {
        var stream = new MemoryStream();
        uint inode = 1000;
        foreach (var file in files)
        {
            var data = Encoding.UTF8.GetBytes(file.Content);
            WriteNewcEntry(stream, inode++, file.Name, data, mode: 0x81A4, nlink: 1);
        }

        WriteNewcEntry(stream, 0, "TRAILER!!!", Array.Empty<byte>(), mode: 0, nlink: 1);
        stream.Position = 0;
        return stream;
    }

    private static ArchiveEntry BuildRegularEntry(string name, string content)
    {
        return new ArchiveEntry
        {
            Name = name,
            Data = Encoding.UTF8.GetBytes(content),
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 42,
                Mode = 0x81A4,
                LinkCount = 1,
                FileType = CpioFileType.Regular,
                UnixPermissions = 0x1A4,
            },
        };
    }

    private sealed class NonSeekableReadStream : MemoryStream
    {
        public NonSeekableReadStream(byte[] buffer)
            : base(buffer)
        {
        }

        public override bool CanSeek => false;

        public override long Seek(long offset, SeekOrigin loc)
        {
            throw new NotSupportedException();
        }

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
    }

    private static void WriteNewcEntry(Stream stream, uint inode, string name, byte[] data, uint mode, uint nlink)
    {
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var nameSize = nameBytes.Length + 1;
        var header = string.Concat(
            "070701",
            Hex8(inode),
            Hex8(mode),
            Hex8(0),
            Hex8(0),
            Hex8(nlink),
            Hex8(0),
            Hex8((uint)data.Length),
            Hex8(0),
            Hex8(0),
            Hex8(0),
            Hex8(0),
            Hex8((uint)nameSize),
            Hex8(0));

        var headerBytes = Encoding.ASCII.GetBytes(header);
        stream.Write(headerBytes);
        stream.Write(nameBytes);
        stream.WriteByte(0);
        PadTo(stream, 4);

        stream.Write(data);
        PadTo(stream, 4);
    }

    private static string Hex8(uint value) => value.ToString("X8");

    private static void PadTo(Stream stream, int alignment)
    {
        var pad = (alignment - (stream.Position % alignment)) % alignment;
        for (var i = 0; i < pad; i++)
        {
            stream.WriteByte(0);
        }
    }

    private static int FindSequence(byte[] haystack, byte[] needle)
    {
        if (needle.Length == 0 || haystack.Length < needle.Length)
        {
            return -1;
        }

        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            var matched = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    matched = false;
                    break;
                }
            }

            if (matched)
            {
                return i;
            }
        }

        return -1;
    }

    private static Dictionary<string, string> BuildRegularFileManifest(IReadOnlyList<ArchiveEntry> entries)
    {
        var contentByPath = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var contentByInode = new Dictionary<(ulong Ino, uint DevMaj, uint DevMin), byte[]>();

        foreach (var entry in entries)
        {
            if (entry.Metadata.FileType == CpioFileType.Regular)
            {
                contentByPath[entry.Name] = entry.Data;
                if (entry.Metadata.Inode != 0 && entry.Data.Length > 0)
                {
                    contentByInode[(entry.Metadata.Inode, entry.Metadata.DeviceMajor, entry.Metadata.DeviceMinor)] = entry.Data;
                }
            }
        }

        foreach (var entry in entries)
        {
            if (entry.Metadata.FileType != CpioFileType.HardLink)
            {
                continue;
            }

            if (entry.LinkName is { Length: > 0 } target && contentByPath.TryGetValue(NormalizePath(target), out var dataByTarget))
            {
                contentByPath[entry.Name] = dataByTarget;
                continue;
            }

            if (contentByInode.TryGetValue((entry.Metadata.Inode, entry.Metadata.DeviceMajor, entry.Metadata.DeviceMinor), out var dataByInode))
            {
                contentByPath[entry.Name] = dataByInode;
            }
        }

        var manifest = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (path, data) in contentByPath)
        {
            manifest[path] = ComputeSha256Hex(data);
        }

        return manifest;
    }

    private static string ComputeSha256Hex(byte[] data)
    {
        var hash = SHA256.HashData(data);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string NormalizePath(string path)
    {
        var normalized = path.Replace('\\', '/');
        normalized = normalized.TrimEnd('/');
        if (normalized.StartsWith("./", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        return normalized;
    }

    private static IReadOnlyList<string> BuildStructureProjection(IReadOnlyList<ArchiveEntry> entries, ArchiveFormat format)
    {
        var projection = new List<string>(entries.Count);
        foreach (var entry in entries)
        {
            var path = NormalizePath(entry.Name);
            if (path.Length == 0)
            {
                continue;
            }

            if (path == "_cpio_test" || path == "_cpio_test/fixtures")
            {
                continue;
            }

            var permOctal = Convert.ToString(entry.Metadata.UnixPermissions, 8);
            var line = string.Create(
                null,
                $"{path}|{entry.Metadata.FileType}|{NormalizePath(entry.LinkName ?? string.Empty)}|perm={permOctal}|size={entry.Data.Length}");

            // Tar/ustar archives generally lose reliable hardlink inode identity in managed projection.
            if (format is ArchiveFormat.Tar or ArchiveFormat.Ustar)
            {
                line = $"{path}|{entry.Metadata.FileType}|{NormalizePath(entry.LinkName ?? string.Empty)}|perm={permOctal}|size={entry.Data.Length}";
            }

            projection.Add(line);
        }

        return projection;
    }

    private static IReadOnlyList<string> BuildRawHeaderProjection(IReadOnlyList<RawCpioHeader> headers)
    {
        var lines = new List<string>(headers.Count);
        foreach (var h in headers)
        {
            var path = NormalizePath(h.Name);
            if (path.Length == 0 || h.IsTrailer)
            {
                continue;
            }

            if (path == "_cpio_test" || path == "_cpio_test/fixtures")
            {
                continue;
            }

            var typeOctal = Convert.ToString((int)h.FileTypeBits, 8);
            var permOctal = Convert.ToString((int)h.Permissions, 8);
            lines.Add($"{path}|magic={h.Magic}|type={typeOctal}|perm={permOctal}|size={h.FileSize}");
        }

        return lines;
    }

    private static IReadOnlyList<RawCpioHeader> ParseRawCpioHeaders(byte[] archiveBytes, ArchiveFormat format)
    {
        using var stream = new MemoryStream(archiveBytes, writable: false);
        var result = new List<RawCpioHeader>();

        while (stream.Position < stream.Length)
        {
            RawCpioHeader header = format switch
            {
                ArchiveFormat.NewAscii or ArchiveFormat.CrcAscii => ParseNewAsciiRawHeader(stream),
                ArchiveFormat.OldAscii or ArchiveFormat.HpOldAscii => ParseOldAsciiRawHeader(stream),
                ArchiveFormat.Binary or ArchiveFormat.HpBinary => ParseBinaryRawHeader(stream),
                _ => throw new NotSupportedException($"Raw CPIO header parser does not support format {format}.")
            };

            result.Add(header);
            if (header.IsTrailer)
            {
                break;
            }
        }

        return result;
    }

    private static RawCpioHeader ParseNewAsciiRawHeader(Stream stream)
    {
        var header = ReadExact(stream, 110);
        var magic = Encoding.ASCII.GetString(header, 0, 6);
        uint mode = ParseHex(header.AsSpan(14, 8));
        int fileSize = checked((int)ParseHex(header.AsSpan(54, 8)));
        int nameSize = checked((int)ParseHex(header.AsSpan(94, 8)));

        var nameBytes = ReadExact(stream, nameSize);
        var name = Encoding.UTF8.GetString(nameBytes, 0, Math.Max(0, nameSize - 1));

        SkipExact(stream, PadSize(110 + nameSize, 4));
        SkipExact(stream, fileSize);
        SkipExact(stream, PadSize(fileSize, 4));

        return CreateRawHeader(magic, name, mode, fileSize);
    }

    private static RawCpioHeader ParseOldAsciiRawHeader(Stream stream)
    {
        var header = ReadExact(stream, 76);
        var magic = Encoding.ASCII.GetString(header, 0, 6);
        uint mode = ParseOctal(header.AsSpan(18, 6));
        int nameSize = checked((int)ParseOctal(header.AsSpan(59, 6)));
        int fileSize = checked((int)ParseOctal(header.AsSpan(65, 11)));

        var nameBytes = ReadExact(stream, nameSize);
        var name = Encoding.UTF8.GetString(nameBytes, 0, Math.Max(0, nameSize - 1));

        SkipExact(stream, fileSize);

        return CreateRawHeader(magic, name, mode, fileSize);
    }

    private static RawCpioHeader ParseBinaryRawHeader(Stream stream)
    {
        var header = ReadExact(stream, 26);
        ushort magicBe = (ushort)((header[0] << 8) | header[1]);
        bool swap = magicBe != 0x71C7;

        ushort mode = ReadUInt16(header.AsSpan(6, 2), swap);
        ushort nameSize = ReadUInt16(header.AsSpan(20, 2), swap);
        ushort fileSizeHigh = ReadUInt16(header.AsSpan(22, 2), swap);
        ushort fileSizeLow = ReadUInt16(header.AsSpan(24, 2), swap);
        int fileSize = (fileSizeHigh << 16) | fileSizeLow;

        var nameBytes = ReadExact(stream, nameSize);
        var name = Encoding.UTF8.GetString(nameBytes, 0, Math.Max(0, nameSize - 1));

        SkipExact(stream, PadSize(26 + nameSize, 2));
        SkipExact(stream, fileSize);
        SkipExact(stream, PadSize(fileSize, 2));

        return CreateRawHeader("070707", name, mode, fileSize);
    }

    private static RawCpioHeader CreateRawHeader(string magic, string name, uint mode, int fileSize)
    {
        var normalizedName = NormalizePath(name);
        return new RawCpioHeader(
            normalizedName,
            magic,
            mode & 0xF000,
            mode & 0x0FFF,
            fileSize,
            string.Equals(normalizedName, "TRAILER!!!", StringComparison.Ordinal));
    }

    private static uint ParseHex(ReadOnlySpan<byte> text) => uint.Parse(Encoding.ASCII.GetString(text), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private static uint ParseOctal(ReadOnlySpan<byte> text)
    {
        var value = Encoding.ASCII.GetString(text).Trim('\0', ' ');
        return value.Length == 0 ? 0U : Convert.ToUInt32(value, 8);
    }

    private static ushort ReadUInt16(ReadOnlySpan<byte> source, bool swap)
    {
        ushort value = (ushort)((source[0] << 8) | source[1]);
        return swap ? (ushort)((value >> 8) | (value << 8)) : value;
    }

    private static int PadSize(int size, int align) => (align - (size % align)) % align;

    private static byte[] ReadExact(Stream stream, int size)
    {
        var buffer = new byte[size];
        var offset = 0;
        while (offset < size)
        {
            var read = stream.Read(buffer, offset, size - offset);
            if (read == 0)
            {
                throw new EndOfStreamException("Unexpected end while parsing cpio header.");
            }

            offset += read;
        }

        return buffer;
    }

    private static void SkipExact(Stream stream, int size)
    {
        if (size <= 0)
        {
            return;
        }

        var scratch = new byte[Math.Min(4096, size)];
        var remaining = size;
        while (remaining > 0)
        {
            var step = Math.Min(remaining, scratch.Length);
            var read = stream.Read(scratch, 0, step);
            if (read != step)
            {
                throw new EndOfStreamException("Unexpected end while skipping parsed payload.");
            }

            remaining -= step;
        }
    }

    private sealed class TestDataset
    {
        private readonly Dictionary<string, TarItem> _items;

        private TestDataset(Dictionary<string, TarItem> items)
        {
            _items = items;
        }

        public static TestDataset Load()
        {
            var path = ResolveTestTarPath();
            using var fs = File.OpenRead(path);
            using var reader = new TarReader(fs, leaveOpen: false);
            var items = new Dictionary<string, TarItem>(StringComparer.Ordinal);

            while (reader.GetNextEntry(copyData: true) is { } entry)
            {
                var data = Array.Empty<byte>();
                if (entry.DataStream is not null)
                {
                    using var ms = new MemoryStream();
                    entry.DataStream.CopyTo(ms);
                    data = ms.ToArray();
                }

                items[entry.Name] = new TarItem(
                    entry.Name,
                    entry.EntryType,
                    entry.LinkName,
                    data,
                    entry.Mode,
                    entry.Uid,
                    entry.Gid,
                    entry.ModificationTime.ToUnixTimeSeconds());
            }

            return new TestDataset(items);
        }

        public byte[] ReadArchiveBytes(string key)
        {
            return ReadFileBytes($"_cpio_test/archives/{key}.cpio");
        }

        public Dictionary<string, string> ReadBaselineManifest() => ReadManifest("baseline");

        public Dictionary<string, string> ReadManifest(string key)
        {
            var text = Encoding.UTF8.GetString(ReadFileBytes($"_cpio_test/{key}.sha256"));
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var line in lines)
            {
                var parts = line.Split("  ", 2, StringSplitOptions.None);
                if (parts.Length != 2)
                {
                    continue;
                }

                var path = NormalizePath(parts[1]);
                map[path] = parts[0].Trim();
            }

            return map;
        }

        public IReadOnlyList<ArchiveEntry> BuildFixtureEntries()
        {
            var result = new List<ArchiveEntry>();

            result.Add(new ArchiveEntry
            {
                Name = ".",
                Data = Array.Empty<byte>(),
                Metadata = new ArchiveEntryMetadata
                {
                    Inode = 1999,
                    Mode = 0x41ED,
                    UserId = 0,
                    GroupId = 0,
                    LinkCount = 2,
                    ModificationTimeUnixSeconds = 1,
                    FileType = CpioFileType.Directory,
                    UnixPermissions = 0x1ED,
                },
            });

            var fixtureItems = _items.Values
                .Where(i => i.Path.StartsWith("_cpio_test/fixtures/", StringComparison.Ordinal))
                .OrderBy(i => i.Path, StringComparer.Ordinal)
                .ToList();

            var inodeMap = new Dictionary<string, ulong>(StringComparer.Ordinal)
            {
                ["hello.txt"] = 2000,
                ["hello.hardlink"] = 2000,
            };
            ulong nextInode = 3000;

            foreach (var item in fixtureItems)
            {
                var relativePath = NormalizeFixtureRelativePath(item.Path);
                if (string.IsNullOrEmpty(relativePath))
                {
                    continue;
                }

                if (item.Type == TarEntryType.Directory)
                {
                    result.Add(new ArchiveEntry
                    {
                        Name = relativePath.TrimEnd('/'),
                        Data = Array.Empty<byte>(),
                        Metadata = new ArchiveEntryMetadata
                        {
                            Inode = nextInode++,
                            Mode = 0x41ED,
                            UserId = 0,
                            GroupId = 0,
                            LinkCount = 2,
                            ModificationTimeUnixSeconds = item.Mtime,
                            FileType = CpioFileType.Directory,
                            UnixPermissions = 0x1ED,
                        },
                    });
                    continue;
                }

                if (item.Type == TarEntryType.SymbolicLink)
                {
                    result.Add(new ArchiveEntry
                    {
                        Name = relativePath,
                        LinkName = NormalizeFixtureRelativePath(item.LinkName ?? string.Empty),
                        Data = Array.Empty<byte>(),
                        Metadata = new ArchiveEntryMetadata
                        {
                            Inode = nextInode++,
                            Mode = 0xA1FF,
                            UserId = 0,
                            GroupId = 0,
                            LinkCount = 1,
                            ModificationTimeUnixSeconds = item.Mtime,
                            FileType = CpioFileType.SymbolicLink,
                            UnixPermissions = 0x1FF,
                        },
                    });
                    continue;
                }

                var data = ResolveFixtureFileData(relativePath);
                if (!inodeMap.TryGetValue(relativePath, out var inode))
                {
                    inode = nextInode++;
                    inodeMap[relativePath] = inode;
                }

                var isHardlink = relativePath == "hello.hardlink";
                result.Add(new ArchiveEntry
                {
                    Name = relativePath,
                    LinkName = null,
                    Data = data,
                    Metadata = new ArchiveEntryMetadata
                    {
                        Inode = inode,
                        Mode = 0x81A4,
                        UserId = 0,
                        GroupId = 0,
                        LinkCount = isHardlink || relativePath == "hello.txt" ? 2UL : 1UL,
                        ModificationTimeUnixSeconds = item.Mtime,
                        FileType = CpioFileType.Regular,
                        UnixPermissions = 0x1A4,
                    },
                });
            }

            return result;
        }

        private byte[] ResolveFixtureFileData(string relativePath)
        {
            var fullPath = $"_cpio_test/fixtures/{relativePath}";
            if (!_items.TryGetValue(fullPath, out var item))
            {
                throw new FileNotFoundException($"Fixture file not found in test.tar: {fullPath}");
            }

            if (item.Type == TarEntryType.HardLink)
            {
                var linkTarget = NormalizeFixtureRelativePath(item.LinkName ?? string.Empty);
                return ResolveFixtureFileData(linkTarget);
            }

            return item.Data;
        }

        private static string NormalizeFixtureRelativePath(string path)
        {
            var normalized = NormalizePath(path);
            if (normalized == "_cpio_test/fixtures")
            {
                return string.Empty;
            }

            const string prefix = "_cpio_test/fixtures/";
            if (normalized.StartsWith(prefix, StringComparison.Ordinal))
            {
                normalized = normalized[prefix.Length..];
            }

            return normalized;
        }

        private byte[] ReadFileBytes(string path)
        {
            if (!_items.TryGetValue(path, out var item))
            {
                throw new FileNotFoundException($"Path not found in test.tar: {path}");
            }

            return item.Data;
        }

        private static string ResolveTestTarPath()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null)
            {
                var direct = Path.Combine(dir.FullName, "test.tar");
                if (File.Exists(direct))
                {
                    return direct;
                }

                var nested = Path.Combine(dir.FullName, "FirmwareKit.CPIO.Tests", "test.tar");
                if (File.Exists(nested))
                {
                    return nested;
                }

                dir = dir.Parent;
            }

            throw new FileNotFoundException("Unable to locate test.tar for dataset-driven tests.");
        }
    }

    private sealed record TarItem(
        string Path,
        TarEntryType Type,
        string? LinkName,
        byte[] Data,
        UnixFileMode Mode,
        int Uid,
        int Gid,
        long Mtime);

    private sealed record RawCpioHeader(
        string Name,
        string Magic,
        uint FileTypeBits,
        uint Permissions,
        int FileSize,
        bool IsTrailer);
}
