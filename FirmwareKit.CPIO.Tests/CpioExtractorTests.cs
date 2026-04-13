using FirmwareKit.CPIO.Extraction;
using FirmwareKit.CPIO.Model;
using FirmwareKit.CPIO.Platform;
using Xunit;

namespace FirmwareKit.CPIO.Tests;

public sealed class CpioExtractorTests
{
    [Fact]
    public void ExtractToDirectory_WithRestoreOptions_InvokesPermissionAndOwnershipRestore()
    {
        var fake = new FakePlatformFileSystem();
        var extractor = new CpioExtractor(fake);

        var entry = new ArchiveEntry
        {
            Name = "hello.txt",
            Data = System.Text.Encoding.UTF8.GetBytes("abc"),
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 1,
                Mode = 0x81A4,
                UserId = 123,
                GroupId = 456,
                LinkCount = 1,
                FileType = CpioFileType.Regular,
                UnixPermissions = 0x1A4,
            },
        };

        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        try
        {
            extractor.ExtractToDirectory(
                new[] { entry },
                tempRoot,
                new ExtractOptions
                {
                    RestorePermissions = true,
                    RestoreOwnership = true,
                });

            Assert.Single(fake.PermissionCalls);
            Assert.Single(fake.OwnershipCalls);

            var permissionCall = fake.PermissionCalls[0];
            Assert.Equal(0x1A4, permissionCall.Permissions);
            Assert.True(permissionCall.FollowSymlink);

            var ownershipCall = fake.OwnershipCalls[0];
            Assert.Equal((uint)123, ownershipCall.Uid);
            Assert.Equal((uint)456, ownershipCall.Gid);
            Assert.True(ownershipCall.FollowSymlink);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_SymlinkOwnership_UsesNoFollowSymlink()
    {
        var fake = new FakePlatformFileSystem();
        var extractor = new CpioExtractor(fake);

        var entry = new ArchiveEntry
        {
            Name = "link.txt",
            LinkName = "target.txt",
            Data = Array.Empty<byte>(),
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 2,
                Mode = 0xA1FF,
                UserId = 1,
                GroupId = 2,
                LinkCount = 1,
                FileType = CpioFileType.SymbolicLink,
                UnixPermissions = 0x1FF,
            },
        };

        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        try
        {
            extractor.ExtractToDirectory(
                new[] { entry },
                tempRoot,
                new ExtractOptions
                {
                    RestorePermissions = true,
                    RestoreOwnership = true,
                });

            Assert.Empty(fake.PermissionCalls);
            Assert.Single(fake.OwnershipCalls);
            Assert.False(fake.OwnershipCalls[0].FollowSymlink);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_Fifo_InvokesPlatformFifoCreation()
    {
        var fake = new FakePlatformFileSystem
        {
            FifoCreateResult = true,
        };
        var extractor = new CpioExtractor(fake);

        var entry = new ArchiveEntry
        {
            Name = "pipe.fifo",
            Data = Array.Empty<byte>(),
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 3,
                Mode = 0x11A4,
                LinkCount = 1,
                FileType = CpioFileType.Fifo,
                UnixPermissions = 0x1A4,
            },
        };

        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        try
        {
            extractor.ExtractToDirectory(
                new[] { entry },
                tempRoot,
                new ExtractOptions
                {
                    RestoreSpecialFiles = true,
                    FallbackToRegularFileForUnsupportedSpecialFiles = false,
                });

            Assert.Single(fake.FifoCalls);
            Assert.Equal(0x1A4, fake.FifoCalls[0].Permissions);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_UnsupportedSpecialFile_FallbackCreatesRegularFile()
    {
        var fake = new FakePlatformFileSystem
        {
            CharacterDeviceCreateResult = false,
        };
        var extractor = new CpioExtractor(fake);

        var entry = new ArchiveEntry
        {
            Name = "char.dev",
            Data = Array.Empty<byte>(),
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 4,
                Mode = 0x21A4,
                LinkCount = 1,
                FileType = CpioFileType.CharacterDevice,
                UnixPermissions = 0x1A4,
                RDeviceMajor = 10,
                RDeviceMinor = 20,
            },
        };

        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        var targetPath = Path.Combine(tempRoot, "char.dev");
        try
        {
            extractor.ExtractToDirectory(
                new[] { entry },
                tempRoot,
                new ExtractOptions
                {
                    RestoreSpecialFiles = true,
                    FallbackToRegularFileForUnsupportedSpecialFiles = true,
                });

            Assert.Single(fake.CharacterDeviceCalls);
            Assert.True(File.Exists(targetPath));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_WithExtendedAttributes_InvokesPlatformXattrRestore()
    {
        var fake = new FakePlatformFileSystem();
        var extractor = new CpioExtractor(fake);

        var entry = new ArchiveEntry
        {
            Name = "xattr.txt",
            Data = System.Text.Encoding.UTF8.GetBytes("payload"),
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 5,
                Mode = 0x81A4,
                LinkCount = 1,
                FileType = CpioFileType.Regular,
                UnixPermissions = 0x1A4,
                ExtendedAttributes = new Dictionary<string, byte[]>
                {
                    ["user.test"] = new byte[] { 0x01, 0x02, 0x03 },
                },
            },
        };

        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        try
        {
            extractor.ExtractToDirectory(
                new[] { entry },
                tempRoot,
                new ExtractOptions
                {
                    RestoreExtendedAttributes = true,
                });

            Assert.Single(fake.XattrCalls);
            Assert.Equal("user.test", fake.XattrCalls[0].Name);
            Assert.True(fake.XattrCalls[0].FollowSymlink);
            Assert.Equal(new byte[] { 0x01, 0x02, 0x03 }, fake.XattrCalls[0].Value);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_SymlinkExtendedAttributes_UsesNoFollowSymlink()
    {
        var fake = new FakePlatformFileSystem();
        var extractor = new CpioExtractor(fake);

        var entry = new ArchiveEntry
        {
            Name = "link-xattr.txt",
            LinkName = "target.txt",
            Data = Array.Empty<byte>(),
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 6,
                Mode = 0xA1FF,
                LinkCount = 1,
                FileType = CpioFileType.SymbolicLink,
                UnixPermissions = 0x1FF,
                ExtendedAttributes = new Dictionary<string, byte[]>
                {
                    ["user.link"] = new byte[] { 0xAA },
                },
            },
        };

        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        try
        {
            extractor.ExtractToDirectory(
                new[] { entry },
                tempRoot,
                new ExtractOptions
                {
                    RestoreExtendedAttributes = true,
                });

            Assert.Single(fake.XattrCalls);
            Assert.False(fake.XattrCalls[0].FollowSymlink);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_WhenXattrRestoreDisabled_DoesNotInvokeXattrSetter()
    {
        var fake = new FakePlatformFileSystem();
        var extractor = new CpioExtractor(fake);

        var entry = new ArchiveEntry
        {
            Name = "xattr-disabled.txt",
            Data = System.Text.Encoding.UTF8.GetBytes("payload"),
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 7,
                Mode = 0x81A4,
                LinkCount = 1,
                FileType = CpioFileType.Regular,
                UnixPermissions = 0x1A4,
                ExtendedAttributes = new Dictionary<string, byte[]>
                {
                    ["user.disabled"] = new byte[] { 0x10 },
                },
            },
        };

        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        try
        {
            extractor.ExtractToDirectory(
                new[] { entry },
                tempRoot,
                new ExtractOptions
                {
                    RestoreExtendedAttributes = false,
                });

            Assert.Empty(fake.XattrCalls);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_WithSelectionAndRename_AppliesTransformPipeline()
    {
        var fake = new FakePlatformFileSystem();
        var extractor = new CpioExtractor(fake);

        var entries = new[]
        {
            new ArchiveEntry
            {
                Name = "hello.txt",
                Data = System.Text.Encoding.UTF8.GetBytes("hello"),
                Metadata = new ArchiveEntryMetadata
                {
                    Inode = 11,
                    Mode = 0x81A4,
                    LinkCount = 1,
                    FileType = CpioFileType.Regular,
                    UnixPermissions = 0x1A4,
                },
            },
            new ArchiveEntry
            {
                Name = "skip.txt",
                Data = System.Text.Encoding.UTF8.GetBytes("skip"),
                Metadata = new ArchiveEntryMetadata
                {
                    Inode = 12,
                    Mode = 0x81A4,
                    LinkCount = 1,
                    FileType = CpioFileType.Regular,
                    UnixPermissions = 0x1A4,
                },
            },
            new ArchiveEntry
            {
                Name = "note.bin",
                Data = System.Text.Encoding.UTF8.GetBytes("bin"),
                Metadata = new ArchiveEntryMetadata
                {
                    Inode = 13,
                    Mode = 0x81A4,
                    LinkCount = 1,
                    FileType = CpioFileType.Regular,
                    UnixPermissions = 0x1A4,
                },
            },
        };

        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        try
        {
            extractor.ExtractToDirectory(
                entries,
                tempRoot,
                new ExtractOptions
                {
                    IncludePatterns = new[] { "*.txt" },
                    ExcludePatterns = new[] { "skip*" },
                    RenameMap = new Dictionary<string, string>
                    {
                        ["hello.txt"] = "renamed/hello.txt",
                    },
                });

            Assert.True(File.Exists(Path.Combine(tempRoot, "renamed", "hello.txt")));
            Assert.False(File.Exists(Path.Combine(tempRoot, "hello.txt")));
            Assert.False(File.Exists(Path.Combine(tempRoot, "skip.txt")));
            Assert.False(File.Exists(Path.Combine(tempRoot, "note.bin")));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_StrictPlatformCompatibility_ThrowsOnUnsupportedCapability()
    {
        var fake = new FakePlatformFileSystem
        {
            Capabilities = new PlatformCapabilities
            {
                SupportsHardLinks = true,
                SupportsSpecialFiles = true,
                SupportsUnixPermissions = true,
                SupportsUnixOwnership = true,
                SupportsExtendedAttributes = false,
            },
        };

        var extractor = new CpioExtractor(fake);
        var entry = new ArchiveEntry
        {
            Name = "xattr.txt",
            Data = System.Text.Encoding.UTF8.GetBytes("x"),
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 21,
                Mode = 0x81A4,
                LinkCount = 1,
                FileType = CpioFileType.Regular,
                UnixPermissions = 0x1A4,
                ExtendedAttributes = new Dictionary<string, byte[]>
                {
                    ["user.test"] = new byte[] { 0x01 },
                },
            },
        };

        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Throws<PlatformNotSupportedException>(() =>
                extractor.ExtractToDirectory(
                    new[] { entry },
                    tempRoot,
                    new ExtractOptions
                    {
                        RestoreExtendedAttributes = true,
                        StrictPlatformCompatibility = true,
                    }));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_AbsolutePath_DefaultPolicy_StripsRoot()
    {
        var extractor = new CpioExtractor(new FakePlatformFileSystem());
        var entry = new ArchiveEntry
        {
            Name = "/abs/path/hello.txt",
            Data = System.Text.Encoding.UTF8.GetBytes("ok"),
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 31,
                Mode = 0x81A4,
                LinkCount = 1,
                FileType = CpioFileType.Regular,
                UnixPermissions = 0x1A4,
            },
        };

        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        try
        {
            extractor.ExtractToDirectory(new[] { entry }, tempRoot, new ExtractOptions());

            var target = Path.Combine(tempRoot, "abs", "path", "hello.txt");
            Assert.True(File.Exists(target));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_AbsolutePathReject_Throws()
    {
        var extractor = new CpioExtractor(new FakePlatformFileSystem());
        var entry = new ArchiveEntry
        {
            Name = "/etc/passwd",
            Data = Array.Empty<byte>(),
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 32,
                Mode = 0x81A4,
                LinkCount = 1,
                FileType = CpioFileType.Regular,
                UnixPermissions = 0x1A4,
            },
        };

        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Throws<InvalidDataException>(() =>
                extractor.ExtractToDirectory(
                    new[] { entry },
                    tempRoot,
                    new ExtractOptions
                    {
                        AbsolutePathPolicy = AbsolutePathPolicy.Reject,
                    }));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_MakeDirectoriesFalse_MissingParentThrows()
    {
        var extractor = new CpioExtractor(new FakePlatformFileSystem());
        var entry = new ArchiveEntry
        {
            Name = "nested/hello.txt",
            Data = System.Text.Encoding.UTF8.GetBytes("ok"),
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 33,
                Mode = 0x81A4,
                LinkCount = 1,
                FileType = CpioFileType.Regular,
                UnixPermissions = 0x1A4,
            },
        };

        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempRoot);
            Assert.Throws<DirectoryNotFoundException>(() =>
                extractor.ExtractToDirectory(
                    new[] { entry },
                    tempRoot,
                    new ExtractOptions
                    {
                        MakeDirectories = false,
                    }));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_PathTraversalPrefixBypass_Throws()
    {
        var extractor = new CpioExtractor(new FakePlatformFileSystem());
        var entry = new ArchiveEntry
        {
            Name = "../dest2/escape.txt",
            Data = System.Text.Encoding.UTF8.GetBytes("escape"),
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 34,
                Mode = 0x81A4,
                LinkCount = 1,
                FileType = CpioFileType.Regular,
                UnixPermissions = 0x1A4,
            },
        };

        var baseRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        var destination = Path.Combine(baseRoot, "dest");
        var escapedTarget = Path.Combine(baseRoot, "dest2", "escape.txt");

        try
        {
            Directory.CreateDirectory(destination);

            Assert.Throws<InvalidDataException>(() =>
                extractor.ExtractToDirectory(new[] { entry }, destination, new ExtractOptions()));

            Assert.False(File.Exists(escapedTarget));
        }
        finally
        {
            if (Directory.Exists(baseRoot))
            {
                Directory.Delete(baseRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_WithSwapBoth_TransformsRegularPayload()
    {
        var extractor = new CpioExtractor(new FakePlatformFileSystem());
        var entry = new ArchiveEntry
        {
            Name = "swap.bin",
            Data = new byte[] { 0x01, 0x02, 0x03, 0x04 },
            Metadata = new ArchiveEntryMetadata
            {
                Inode = 34,
                Mode = 0x81A4,
                LinkCount = 1,
                FileType = CpioFileType.Regular,
                UnixPermissions = 0x1A4,
            },
        };

        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        try
        {
            extractor.ExtractToDirectory(
                new[] { entry },
                tempRoot,
                new ExtractOptions
                {
                    DataSwapMode = DataSwapMode.SwapBoth,
                });

            var data = File.ReadAllBytes(Path.Combine(tempRoot, "swap.bin"));
            Assert.Equal(new byte[] { 0x04, 0x03, 0x02, 0x01 }, data);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractToDirectory_WithPatternFileAndNonMatching_ExcludesMatched()
    {
        var fake = new FakePlatformFileSystem();
        var extractor = new CpioExtractor(fake);

        var entries = new[]
        {
            new ArchiveEntry
            {
                Name = "a.txt",
                Data = System.Text.Encoding.UTF8.GetBytes("A"),
                Metadata = new ArchiveEntryMetadata
                {
                    Inode = 35,
                    Mode = 0x81A4,
                    LinkCount = 1,
                    FileType = CpioFileType.Regular,
                    UnixPermissions = 0x1A4,
                },
            },
            new ArchiveEntry
            {
                Name = "b.txt",
                Data = System.Text.Encoding.UTF8.GetBytes("B"),
                Metadata = new ArchiveEntryMetadata
                {
                    Inode = 36,
                    Mode = 0x81A4,
                    LinkCount = 1,
                    FileType = CpioFileType.Regular,
                    UnixPermissions = 0x1A4,
                },
            },
        };

        var patternFile = Path.GetTempFileName();
        var tempRoot = Path.Combine(Path.GetTempPath(), "firmwarekit-cpio-tests", Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllText(patternFile, "a.*\n");
            extractor.ExtractToDirectory(
                entries,
                tempRoot,
                new ExtractOptions
                {
                    PatternFilePath = patternFile,
                    NonMatching = true,
                });

            Assert.False(File.Exists(Path.Combine(tempRoot, "a.txt")));
            Assert.True(File.Exists(Path.Combine(tempRoot, "b.txt")));
        }
        finally
        {
            File.Delete(patternFile);
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    private sealed class FakePlatformFileSystem : IPlatformFileSystem
    {
        public PlatformCapabilities Capabilities { get; init; } = new()
        {
            SupportsHardLinks = true,
            SupportsSpecialFiles = true,
            SupportsUnixPermissions = true,
            SupportsUnixOwnership = true,
            SupportsExtendedAttributes = true,
        };

        public List<(string Path, int Permissions, bool FollowSymlink)> PermissionCalls { get; } = new();

        public List<(string Path, uint Uid, uint Gid, bool FollowSymlink)> OwnershipCalls { get; } = new();

        public List<(string Path, int Permissions)> FifoCalls { get; } = new();

        public List<(string Path, int Permissions, uint Major, uint Minor)> CharacterDeviceCalls { get; } = new();

        public List<(string Path, int Permissions, uint Major, uint Minor)> BlockDeviceCalls { get; } = new();

        public List<(string Path, string Name, byte[] Value, bool FollowSymlink)> XattrCalls { get; } = new();

        public bool FifoCreateResult { get; init; } = true;

        public bool CharacterDeviceCreateResult { get; init; } = true;

        public bool BlockDeviceCreateResult { get; init; } = true;

        public bool TryCreateHardLink(string linkPath, string targetPath, out string? error)
        {
            error = null;
            return true;
        }

        public bool TryCreateFifo(string path, int unixPermissions, out string? error)
        {
            FifoCalls.Add((path, unixPermissions));
            error = FifoCreateResult ? null : "fifo unsupported";
            return FifoCreateResult;
        }

        public bool TryCreateCharacterDevice(string path, int unixPermissions, uint major, uint minor, out string? error)
        {
            CharacterDeviceCalls.Add((path, unixPermissions, major, minor));
            error = CharacterDeviceCreateResult ? null : "char unsupported";
            return CharacterDeviceCreateResult;
        }

        public bool TryCreateBlockDevice(string path, int unixPermissions, uint major, uint minor, out string? error)
        {
            BlockDeviceCalls.Add((path, unixPermissions, major, minor));
            error = BlockDeviceCreateResult ? null : "block unsupported";
            return BlockDeviceCreateResult;
        }

        public bool TrySetPermissions(string path, int unixPermissions, bool followSymlink, out string? error)
        {
            PermissionCalls.Add((path, unixPermissions, followSymlink));
            error = null;
            return true;
        }

        public bool TrySetOwnership(string path, uint uid, uint gid, bool followSymlink, out string? error)
        {
            OwnershipCalls.Add((path, uid, gid, followSymlink));
            error = null;
            return true;
        }

        public bool TrySetExtendedAttribute(string path, string name, byte[] value, bool followSymlink, out string? error)
        {
            XattrCalls.Add((path, name, value, followSymlink));
            error = null;
            return true;
        }
    }
}
