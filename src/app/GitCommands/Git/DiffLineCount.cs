namespace GitCommands.Git;

/// <summary>
///  The number of lines added and removed by a change.
/// </summary>
/// <param name="Added">The number of added lines.</param>
/// <param name="Removed">The number of removed lines.</param>
public readonly record struct DiffLineCount(int Added, int Removed)
{
    public static DiffLineCount operator +(DiffLineCount left, DiffLineCount right)
        => new(left.Added + right.Added, left.Removed + right.Removed);

    public override string ToString() => $"+{Added}, -{Removed}";
}
