using GitCommands.Git;
using GitExtensions.Extensibility.Git;
using GitUIPluginInterfaces;

namespace GitUI.UserControls;

public sealed class FileStatusItem
{
    public FileStatusItem(GitRevision? firstRev, GitRevision secondRev, GitItemStatus item, ObjectId baseA = default, ObjectId baseB = default)
    {
        FirstRevision = firstRev;
        SecondRevision = secondRev ?? throw new ArgumentNullException(nameof(secondRev));
        Item = item ?? throw new ArgumentNullException(nameof(item));
        BaseA = baseA;
        BaseB = baseB;
    }

    /// <summary>
    /// First (Parent or A in diff)
    /// Can be null for the initial commit.
    /// </summary>
    public GitRevision? FirstRevision { get; }

    /// <summary>
    /// Selected (current or B in diff)
    /// The revision selected, the primary for which info exists.
    /// </summary>
    public GitRevision SecondRevision { get; }

    /// <summary>
    /// If ranges are selected, the first commit (base) for <see cref="FirstRevision"/> (head).
    /// </summary>
    public ObjectId BaseA { get; }

    /// <summary>
    /// If ranges are selected, the first commit (base) for <see cref="SecondRevision"/> (head).
    /// </summary>
    public ObjectId BaseB { get; }

    /// <summary>
    /// The status item in the list.
    /// </summary>
    public GitItemStatus Item { get; }

    /// <summary>
    ///  The diff which contains this item, if known.
    /// </summary>
    public FileStatusWithDescription? Diff { get; init; }

    /// <summary>
    ///  The numbers of added and removed lines,
    ///  <see langword="null"/> if not loaded, not available (e.g. for binary files) or if no line has been changed (e.g. for pure renames).
    /// </summary>
    public DiffLineCount? LineCount
        => !Item.IsSubmodule && Diff?.LineCounts?.TryGetValue(Item.Name, out DiffLineCount lineCount) is true && lineCount != default
            ? lineCount
            : null;

    public override string ToString() => Item.ToString();
}
