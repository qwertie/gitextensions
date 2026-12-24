using GitCommands.Git;
using GitExtensions.Extensibility.Git;
using GitUI;
using GitUI.UserControls;
using GitUIPluginInterfaces;

namespace GitUITests.UserControls;

public class FileStatusItemTests
{
    private const string FileName = "file.txt";

    [Test]
    public void LineCount_should_return_the_count_of_the_file_as_soon_as_loaded()
    {
        DiffLineCount lineCount = new(Added: 123, Removed: 101);
        FileStatusItem item = CreateItem(new GitItemStatus(FileName));

        item.LineCount.Should().BeNull();

        item.Diff!.LineCounts = new Dictionary<string, DiffLineCount> { [FileName] = lineCount };

        item.LineCount.Should().Be(lineCount);
        item.LineCount.ToString().Should().Be("+123, -101");
    }

    [Test]
    public void LineCount_should_be_null_if_no_line_has_been_changed()
    {
        FileStatusItem item = CreateItem(new GitItemStatus(FileName));
        item.Diff!.LineCounts = new Dictionary<string, DiffLineCount> { [FileName] = default };

        item.LineCount.Should().BeNull();
    }

    [Test]
    public void LineCount_should_be_null_for_submodules()
    {
        FileStatusItem item = CreateItem(new GitItemStatus(FileName) { IsSubmodule = true });
        item.Diff!.LineCounts = new Dictionary<string, DiffLineCount> { [FileName] = new(Added: 1, Removed: 1) };

        item.LineCount.Should().BeNull();
    }

    private static FileStatusItem CreateItem(GitItemStatus status)
    {
        GitRevision revision = new(ObjectId.Random());
        return new FileStatusItem(firstRev: null, revision, status)
        {
            Diff = new FileStatusWithDescription(firstRev: null, revision, summary: "", [status])
        };
    }
}
