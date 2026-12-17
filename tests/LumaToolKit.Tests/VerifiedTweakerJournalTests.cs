using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class VerifiedTweakerJournalTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "luma-tweaker-test-" + Guid.NewGuid().ToString("N"));
    public sealed record Snapshot(string TweakId, int OriginalValue);
    private string JournalPath => Path.Combine(_directory, "backup.json");
    private VerifiedTweakerJournal<Snapshot> Journal(string owner = "test-host-and-user") => new(JournalPath, owner);

    [Fact]
    public void OriginalStateIsReadableBeforeAnyMutationAndSurvivesFailure()
    {
        var journal = Journal();
        using var locked = journal.Acquire();
        var original = new Snapshot("sample-tweak", 91);

        Assert.Throws<InvalidOperationException>(() => journal.Apply([], original, () =>
        {
            Assert.Equal(original, Assert.Single(Journal().Read()));
            throw new InvalidOperationException("Simulated interrupted operation");
        }));
        Assert.Equal(original, Assert.Single(journal.Read()));
    }

    [Fact]
    public void UnwritableSnapshotNeverInvokesMutation()
    {
        Directory.CreateDirectory(JournalPath);
        var journal = Journal();
        using var locked = journal.Acquire();
        bool mutated = false;
        var error = Record.Exception(() => journal.Apply([], new("sample-tweak", 91), () => mutated = true));

        Assert.NotNull(error);
        Assert.False(mutated);
    }

    [Fact]
    public void RejectedVerificationRetainsOriginalAndSuccessfulRestoreClearsOnlyItsEntry()
    {
        var journal = Journal();
        using var locked = journal.Acquire();
        var first = new Snapshot("first", 91);
        var second = new Snapshot("second", 17);
        journal.Write([first, second]);

        Assert.Throws<InvalidOperationException>(() =>
            journal.Restore([first, second], first, () => throw new InvalidOperationException("Read-back mismatch")));
        Assert.Equal(new[] { first, second }, journal.Read());

        journal.Restore([first, second], first, () => Assert.Equal(first, journal.Read()[0]));
        Assert.Equal(second, Assert.Single(journal.Read()));
    }

    [Fact]
    public void RejectsDifferentOwnerAndUnboundLegacyAndPreservesExistingBytes()
    {
        Directory.CreateDirectory(_directory);
        var journal = Journal();
        journal.Write([new("sample-tweak", 91)]);
        byte[] expected = File.ReadAllBytes(JournalPath);
        Assert.Throws<InvalidDataException>(() => Journal("different-host-or-user").Read());
        Assert.Equal(expected, File.ReadAllBytes(JournalPath));

        const string legacy = """{"SchemaVersion":1,"Items":[],"AdvancedState":{}}""";
        File.WriteAllText(JournalPath, legacy);
        Assert.Throws<InvalidDataException>(() => journal.Read());
        Assert.Equal(legacy, File.ReadAllText(JournalPath));
    }

    [Theory]
    [InlineData("classic_context_menu", "context", 19045, false)]
    [InlineData("classic_context_menu", "context", 22000, true)]
    [InlineData("explorer_compact_mode", "appearance", 19045, false)]
    [InlineData("show_file_extensions", "appearance", 19045, true)]
    [InlineData("widgets_policy", "appearance", 19045, false)]
    [InlineData("news_interests", "privacy", 26100, false)]
    [InlineData("windows_recall", "privacy", 22631, false)]
    [InlineData("gpu_hags", "system", 18363, false)]
    public void TweakerSectionsAndBuildBoundaries(string id, string section, int build, bool expected)
    {
        var tweak = Assert.Single(TweakerCatalog.Tweaks, tweak => tweak.Id == id);
        Assert.Equal(section, TweakerCatalog.DisplaySection(tweak));
        Assert.Equal(expected, TweakerCatalog.IsBuildSupported(tweak, build));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }
}
