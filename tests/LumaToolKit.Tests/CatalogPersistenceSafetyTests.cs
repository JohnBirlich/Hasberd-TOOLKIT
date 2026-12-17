using System.Reflection;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class CatalogPersistenceSafetyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"luma-catalog-{Guid.NewGuid():N}");
    private readonly PortablePathService _paths;
    private readonly FileLoggerService _logger;

    public CatalogPersistenceSafetyTests()
    {
        Directory.CreateDirectory(_root);
        _paths = new PortablePathService(_root);
        _logger = new FileLoggerService(_paths);
    }

    [Fact]
    public void ProgramsPath_WithNestedOverride_RemovesPhysicalProfileSegment()
    {
        var entry = new AppEntry
        {
            Path = "../Library/Programs/Advanced/diagnostics/Sample/Installer/Sample.exe"
        };

        Assert.Equal("Library/Programs/Diagnostics/Sample/Installer",
            UsbHierarchyCatalog.TryExtractRootRelativeFolder(entry, new FolderPathOverrides { Programs = "Library/Programs" }));
    }

    [Fact]
    public void Migration_WhenNeitherBackupLocationIsWritable_LeavesLegacyFileUntouchedAndDisablesSaving()
    {
        const string legacy = """{"applications":[{"name":"App","path":"../Programs/Utilities/App/app.exe"}]}""";
        File.WriteAllText(_paths.AppsConfigPath, legacy);
        string blockedPath = Path.Combine(_root, "not-a-directory");
        File.WriteAllText(blockedPath, "blocker");

        var testPaths = DispatchProxy.Create<IPathService, BackupPathOverride>();
        var proxy = (BackupPathOverride)(object)testPaths;
        proxy.Paths = _paths;
        proxy.BlockedPath = blockedPath;
        var service = new AppsConfigService(testPaths, _logger);

        ConfigLoadResult loaded = service.Load();

        Assert.True(loaded.Success);
        Assert.False(loaded.WasMigrated);
        Assert.Null(loaded.BackupPath);
        Assert.NotNull(loaded.WarningMessage);
        Assert.Single(loaded.Config.Applications);
        Assert.False(service.Save(loaded.Config, out _));
        Assert.Equal(legacy, File.ReadAllText(_paths.AppsConfigPath));

        proxy.BlockedPath = null;
        loaded = service.Load();
        Assert.True(loaded.WasMigrated);
        Assert.NotNull(loaded.BackupPath);
        Assert.Equal(legacy, File.ReadAllText(loaded.BackupPath));
    }

    [Fact]
    public void OnlineImport_WhenSourcesCannotBeWritten_DoesNotChangeAppsFile()
    {
        const string original = """{"schemaVersion":2,"applications":[]}""";
        File.WriteAllText(_paths.AppsConfigPath, original);
        Directory.CreateDirectory(_paths.SourcesConfigPath);

        Assert.False(SaveImport(out string? error));
        Assert.Contains("sources.json", error);
        Assert.Equal(original, File.ReadAllText(_paths.AppsConfigPath));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlineImport_WhenAppsWriteFails_RestoresOriginalSourcesExactly(bool sourcesExisted)
    {
        Directory.CreateDirectory(_paths.AppsConfigPath);
        byte[] before = [0xef, 0xbb, 0xbf, .. "{\r\n  \"sources\": []\r\n}\r\n"u8];
        if (sourcesExisted) File.WriteAllBytes(_paths.SourcesConfigPath, before);

        Assert.False(SaveImport(out string? error));
        Assert.StartsWith("apps.json:", error);
        Assert.True(Directory.Exists(_paths.AppsConfigPath));
        Assert.Equal(sourcesExisted, File.Exists(_paths.SourcesConfigPath));
        if (sourcesExisted) Assert.Equal(before, File.ReadAllBytes(_paths.SourcesConfigPath));
    }

    [Fact]
    public void OnlineImport_WhenBothWritesSucceed_SavesLinkedEntries()
    {
        Assert.True(SaveImport(out string? error), error);

        var app = Assert.Single(new AppsConfigService(_paths, _logger).Load().Config.Applications);
        var source = Assert.Single(new SourcesService(_paths, _logger).Load(out _).Sources);
        Assert.Equal(app.EffectiveSourceId, source.Id);
    }

    private bool SaveImport(out string? error)
    {
        return OnlineCatalogPersistence.TrySaveImport(
            new AppsConfigService(_paths, _logger),
            new SourcesService(_paths, _logger),
            _paths.SourcesConfigPath,
            new AppsConfig
            {
                Applications =
                [
                    new AppEntry
                    {
                        Id = "app",
                        Name = "App",
                        Profiles = [ProfileKeys.Advanced],
                        Path = "../Programs/Utilities/App/Installer/App.exe"
                    }
                ]
            },
            new SourcesConfig { Sources = [new SourceEntry { Id = "app", Name = "App" }] },
            out error);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    public class BackupPathOverride : DispatchProxy
    {
        public IPathService Paths { get; set; } = null!;
        public string? BlockedPath { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            BlockedPath is not null && targetMethod!.Name is ("get_BackupsDirectory" or "get_BaseDirectory")
                ? BlockedPath
                : targetMethod!.Invoke(Paths, args);
    }
}
