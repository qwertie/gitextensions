using GitExtensions.Extensibility;
using GitExtensions.Extensibility.Git;
using GitExtUtils;
using GitUIPluginInterfaces;

namespace GitCommands.Git;

public interface IDiffLineCountProvider
{
    /// <summary>
    ///  Gets the total number of lines added and removed by a commit compared to its first parent.
    /// </summary>
    /// <param name="commitId">The commit, which must not be artificial.</param>
    /// <param name="cancellationToken">A token to cancel the git process.</param>
    /// <returns>The sum for all text files or <see langword="null"/> if it cannot be determined.</returns>
    Task<DiffLineCount?> GetCommitTotalAsync(ObjectId commitId, CancellationToken cancellationToken);

    /// <summary>
    ///  Gets the numbers of lines added and removed per file.
    /// </summary>
    /// <param name="firstId">The first revision ("A") or a zero id in order to compare <paramref name="secondId"/> to its first parent, if any.</param>
    /// <param name="secondId">The second revision ("B").</param>
    /// <param name="cancellationToken">A token to cancel the git process.</param>
    /// <returns>The line counts by the (new) file name. Binary and untracked files are not contained.</returns>
    Task<IReadOnlyDictionary<string, DiffLineCount>> GetFilesAsync(ObjectId firstId, ObjectId secondId, CancellationToken cancellationToken);
}

/// <summary>
///  Counts added and removed lines using "--numstat".
/// </summary>
public sealed class DiffLineCountProvider : IDiffLineCountProvider
{
    private static readonly IReadOnlyDictionary<string, DiffLineCount> _noFiles = new Dictionary<string, DiffLineCount>();

    private readonly Func<IGitModule> _getModule;
    private readonly RevisionDiffProvider _revisionDiffProvider = new();

    public DiffLineCountProvider(Func<IGitModule> getModule)
    {
        _getModule = getModule;
    }

    public async Task<DiffLineCount?> GetCommitTotalAsync(ObjectId commitId, CancellationToken cancellationToken)
    {
        if (commitId.IsZeroOrArtificial)
        {
            return null;
        }

        string? output = await ExecuteAsync(CreateFirstParentArguments(commitId), useCache: true, cancellationToken);
        return output is null
            ? null
            : Parse(output).Values.Aggregate(default(DiffLineCount), (total, count) => total + count);
    }

    public async Task<IReadOnlyDictionary<string, DiffLineCount>> GetFilesAsync(ObjectId firstId, ObjectId secondId, CancellationToken cancellationToken)
    {
        if (secondId.IsZero
            || firstId == secondId
            || (firstId.IsZero && secondId.IsArtificial)
            || firstId == ObjectId.CombinedDiffId
            || secondId == ObjectId.CombinedDiffId)
        {
            return _noFiles;
        }

        GitArgumentBuilder arguments = firstId.IsZero
            ? CreateFirstParentArguments(secondId)
            : new("diff")
            {
                GetCommonOptions(),
                _revisionDiffProvider.Get(firstId.ToString(), secondId.ToString())
            };

        string? output = await ExecuteAsync(arguments, useCache: !firstId.IsArtificial && !secondId.IsArtificial, cancellationToken);
        return output is null ? _noFiles : Parse(output);
    }

    // The parents known to the revision grid may be rewritten if it is filtered. So let git determine the actual parent.
    private static GitArgumentBuilder CreateFirstParentArguments(ObjectId commitId)
        => new("show")
        {
            "-m",
            "--first-parent",
            "--root",
            "--format=",
            GetCommonOptions(),
            commitId.ToString()
        };

    // Use the same options as for the displayed diffs in order to get matching numbers
    private static ArgumentString GetCommonOptions()
        => new ArgumentBuilder
        {
            "--no-ext-diff",
            "--find-renames",
            "--find-copies",
            { AppSettings.UseHistogramDiffAlgorithm, "--histogram" },
            "--numstat",
            "-z"
        };

    private async Task<string?> ExecuteAsync(GitArgumentBuilder arguments, bool useCache, CancellationToken cancellationToken)
    {
        IGitModule module = _getModule() ?? throw new ArgumentException($"Require a valid instance of {nameof(IGitModule)}");
        if (!module.IsValidGitWorkingDir())
        {
            // The repository may have been closed in the meantime
            return null;
        }

        ExecutionResult result = await module.GitExecutable.ExecuteAsync(
            arguments,
            cache: useCache ? GitModule.GitCommandCache : null,
            throwOnErrorExit: false,
            cancellationToken: cancellationToken);
        return result.ExitedSuccessfully ? result.StandardOutput : null;
    }

    /// <summary>
    ///  Parses the output of "--numstat -z", i.e. "added TAB removed TAB name NUL"
    ///  or "added TAB removed TAB NUL old name NUL new name NUL" for renamed and copied files.
    /// </summary>
    private static Dictionary<string, DiffLineCount> Parse(string output)
    {
        const char fieldSeparator = '\t';
        const char recordSeparator = '\0';

        Dictionary<string, DiffLineCount> counts = [];
        string[] records = output.Split(recordSeparator);
        for (int index = 0; index < records.Length; ++index)
        {
            // File names may contain tabs, too
            string[] fields = records[index].Split(fieldSeparator, count: 3);
            if (fields.Length != 3)
            {
                continue;
            }

            string name = fields[2];
            if (name.Length == 0)
            {
                const int newNameOffset = 2;
                index += newNameOffset;
                if (index >= records.Length)
                {
                    break;
                }

                name = records[index];
            }

            // Git outputs "-" instead of numbers for binary files
            if (int.TryParse(fields[0], out int added) && int.TryParse(fields[1], out int removed))
            {
                counts[name] = new DiffLineCount(added, removed);
            }
        }

        return counts;
    }
}
