using CommonTestUtils;
using GitCommands;
using GitCommands.Git;
using GitExtensions.Extensibility.Git;

namespace GitCommandsTests.Git;

public sealed class DiffLineCountProviderTests
{
    private const string BinaryFile = "binary";
    private const string NewName = "new näme.txt";
    private const string OldName = "old name.txt";
    private const string TextFile = "text.txt";

    private ReferenceRepository _repository = null!;
    private DiffLineCountProvider _provider = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new ReferenceRepository(createCommit: false);
        _provider = new DiffLineCountProvider(() => _repository.Module);
    }

    [TearDown]
    public void TearDown()
    {
        _repository.Dispose();
    }

    [Test]
    public async Task GetCommitTotalAsync_should_sum_up_the_changes_of_a_commit()
    {
        (_, ObjectId second) = CreateCommits();

        (await _provider.GetCommitTotalAsync(second, CancellationToken.None)).Should().Be(new DiffLineCount(Added: 3, Removed: 1));
    }

    [Test]
    public async Task GetCommitTotalAsync_should_count_all_lines_of_the_root_commit()
    {
        (ObjectId first, _) = CreateCommits();

        (await _provider.GetCommitTotalAsync(first, CancellationToken.None)).Should().Be(new DiffLineCount(Added: 9, Removed: 0));
    }

    [Test]
    public async Task GetCommitTotalAsync_should_compare_a_merge_commit_to_its_first_parent()
    {
        CreateCommits();
        Run("branch side");
        WriteFile("main.txt", "1\n");
        Commit();
        Run("checkout -q side");
        WriteFile("side.txt", "1\n2\n");
        Commit();
        Run("checkout -q -");
        Run("merge -q --no-ff -m merge side");

        (await _provider.GetCommitTotalAsync(GetHead(), CancellationToken.None)).Should().Be(new DiffLineCount(Added: 2, Removed: 0));
    }

    [Test]
    public async Task GetCommitTotalAsync_should_return_null_if_not_available()
    {
        CreateCommits();

        (await _provider.GetCommitTotalAsync(ObjectId.WorkTreeId, CancellationToken.None)).Should().BeNull();
        (await _provider.GetCommitTotalAsync(ObjectId.Random(), CancellationToken.None)).Should().BeNull();
    }

    [Test]
    public async Task TryGetCachedCommitTotal_should_return_total_only_after_it_was_loaded()
    {
        (ObjectId first, ObjectId second) = CreateCommits();

        _provider.TryGetCachedCommitTotal(second).Should().BeNull();

        DiffLineCount? total = await _provider.GetCommitTotalAsync(second, CancellationToken.None);

        total.Should().NotBeNull();
        _provider.TryGetCachedCommitTotal(second).Should().Be(total);
        _provider.TryGetCachedCommitTotal(first).Should().BeNull();
    }

    [Test]
    public async Task TryGetCachedCommitTotal_should_distinguish_the_diff_algorithm()
    {
        (_, ObjectId second) = CreateCommits();
        bool originalValue = AppSettings.UseHistogramDiffAlgorithm;
        try
        {
            AppSettings.UseHistogramDiffAlgorithm.Value = false;
            await _provider.GetCommitTotalAsync(second, CancellationToken.None);

            AppSettings.UseHistogramDiffAlgorithm.Value = true;
            _provider.TryGetCachedCommitTotal(second).Should().BeNull();
        }
        finally
        {
            AppSettings.UseHistogramDiffAlgorithm.Value = originalValue;
        }
    }

    [Test]
    public async Task TryGetCachedCommitTotal_should_not_cache_failures()
    {
        CreateCommits();
        ObjectId unknownId = ObjectId.Random();

        await _provider.GetCommitTotalAsync(unknownId, CancellationToken.None);

        _provider.TryGetCachedCommitTotal(unknownId).Should().BeNull();
    }

    [Test]
    public async Task GetFilesAsync_should_use_the_new_name_of_renamed_files_and_omit_binary_files()
    {
        (ObjectId first, ObjectId second) = CreateCommits();

        (await _provider.GetFilesAsync(first, second, CancellationToken.None)).Should().BeEquivalentTo(new Dictionary<string, DiffLineCount>
        {
            [NewName] = new(Added: 1, Removed: 0),
            [TextFile] = new(Added: 2, Removed: 1)
        });
    }

    [Test]
    public async Task GetFilesAsync_should_list_all_text_files_of_the_root_commit()
    {
        (ObjectId first, _) = CreateCommits();

        (await _provider.GetFilesAsync(firstId: default, first, CancellationToken.None)).Should().BeEquivalentTo(new Dictionary<string, DiffLineCount>
        {
            [OldName] = new(Added: 6, Removed: 0),
            [TextFile] = new(Added: 3, Removed: 0)
        });
    }

    [Test]
    public async Task GetFilesAsync_should_support_artificial_commits_and_not_cache_them()
    {
        CreateCommits();

        WriteFile(TextFile, "staged\n");
        Run("add .");
        (await _provider.GetFilesAsync(GetHead(), ObjectId.IndexId, CancellationToken.None))[TextFile].Should().Be(new DiffLineCount(Added: 1, Removed: 4));

        WriteFile(TextFile, "staged\nunstaged\n");
        (await _provider.GetFilesAsync(ObjectId.IndexId, ObjectId.WorkTreeId, CancellationToken.None))[TextFile].Should().Be(new DiffLineCount(Added: 1, Removed: 0));

        WriteFile(TextFile, "staged\nunstaged\nmore\n");
        (await _provider.GetFilesAsync(ObjectId.IndexId, ObjectId.WorkTreeId, CancellationToken.None))[TextFile].Should().Be(new DiffLineCount(Added: 2, Removed: 0));
    }

    [Test]
    public async Task GetFilesAsync_should_ignore_the_combined_diff()
    {
        (_, ObjectId second) = CreateCommits();

        (await _provider.GetFilesAsync(ObjectId.CombinedDiffId, second, CancellationToken.None)).Should().BeEmpty();
    }

    private (ObjectId First, ObjectId Second) CreateCommits()
    {
        WriteFile(OldName, "1\n2\n3\n4\n5\n6\n");
        WriteFile(TextFile, "a\nb\nc\n");
        WriteFile(BinaryFile, "\0\u0001");
        ObjectId first = Commit();

        Run($"mv \"{OldName}\" \"{NewName}\"");
        WriteFile(NewName, "1\n2\n3\n4\n5\n6\n7\n");
        WriteFile(TextFile, "a\nB\nc\nd\n");
        WriteFile(BinaryFile, "\0\u0002");
        ObjectId second = Commit();

        return (first, second);
    }

    private ObjectId Commit()
    {
        Run("add .");
        Run("commit -q -m message");
        return GetHead();
    }

    private ObjectId GetHead()
        => _repository.Module.RevParse("HEAD");

    private void Run(string arguments)
        => _repository.Module.GitExecutable.RunCommand(arguments).Should().BeTrue();

    private void WriteFile(string name, string content)
        => File.WriteAllText(Path.Combine(_repository.Module.WorkingDir, name), content);
}
