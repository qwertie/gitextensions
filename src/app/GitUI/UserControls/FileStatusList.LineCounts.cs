using GitCommands;
using GitCommands.Git;
using GitExtUtils;
using GitUI.UserControls;
using Microsoft.VisualStudio.Threading;

namespace GitUI;

partial class FileStatusList
{
    private readonly IDiffLineCountProvider _diffLineCountProvider;
    private readonly CancellationTokenSequence _lineCountSequence = new();

    // Not every form using this control shall run additional git commands
    private bool _canShowLineCounts = false;

    private static string GetLineCountSuffix(TreeNode node)
        => node.Tag is FileStatusItem { LineCount: DiffLineCount lineCount } ? $"  {lineCount}" : "";

    private void LoadLineCounts(IReadOnlyList<FileStatusWithDescription> diffs)
    {
        CancellationToken cancellationToken = _lineCountSequence.Next();
        if (!_canShowLineCounts || _isFileTreeMode || !AppSettings.ShowLineCountsInDiffFileList)
        {
            return;
        }

        FileStatusWithDescription[] diffsToLoad = [.. diffs.Where(IsLoadingRequired)];
        if (diffsToLoad.Length > 0)
        {
            ThreadHelper.FileAndForget(LoadAsync);
        }

        return;

        static bool IsLoadingRequired(FileStatusWithDescription diff)
            => diff.LineCounts is null
                && diff.Statuses.Any(item => !item.IsRangeDiff && !item.IsStatusOnly)
                && !FileStatusDiffCalculator.IsGrepItemStatuses(diff);

        async Task LoadAsync()
        {
            foreach (FileStatusWithDescription diff in diffsToLoad)
            {
                IReadOnlyDictionary<string, DiffLineCount> lineCounts
                    = await _diffLineCountProvider.GetFilesAsync(diff.FirstRev?.ObjectId ?? default, diff.SecondRev.ObjectId, cancellationToken);

                await this.SwitchToMainThreadAsync(cancellationToken);
                diff.LineCounts = lineCounts;
                ShowLineCounts(diff);
                await TaskScheduler.Default;
            }
        }

        void ShowLineCounts(FileStatusWithDescription diff)
        {
            try
            {
                FileStatusListView.BeginUpdate();

                foreach (TreeNode node in FileStatusListView.Items())
                {
                    if (node.Tag is FileStatusItem item && item.Diff == diff)
                    {
                        // The text is drawn by this control, but it determines the scrollable width and is used for accessibility
                        node.Text += GetLineCountSuffix(node);
                    }
                }
            }
            finally
            {
                FileStatusListView.EndUpdate();
            }
        }
    }
}
