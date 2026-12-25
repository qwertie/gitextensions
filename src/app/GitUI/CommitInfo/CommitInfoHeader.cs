using System.Reactive.Linq;
using GitCommands;
using GitCommands.Git;
using GitExtensions.Extensibility.Git;
using GitExtUtils;
using GitUI.Editor.RichTextBoxExtension;
using GitUI.UserControls;
using GitUIPluginInterfaces;
using ResourceManager;
using ResourceManager.CommitDataRenders;

namespace GitUI.CommitInfo;

public partial class CommitInfoHeader : GitModuleControl
{
    private readonly IDateFormatter _dateFormatter = new DateFormatter();
    private readonly ILinkFactory _linkFactory = new LinkFactory();
    private readonly ICommitDataManager _commitDataManager;
    private readonly ICommitDataHeaderRenderer _commitDataHeaderRenderer;
    private readonly IDiffLineCountProvider _diffLineCountProvider;
    private readonly CancellationTokenSequence _lineCountSequence = new();
    private readonly IDisposable _rtbResizedSubscription;

    public event EventHandler<CommandEventArgs>? CommandClicked;

    public CommitInfoHeader()
    {
        InitializeComponent();
        InitializeComplete();

        TabbedHeaderLabelFormatter labelFormatter = new();
        TabbedHeaderRenderStyleProvider headerRenderer = new();

        _commitDataManager = new CommitDataManager(() => Module);
        _diffLineCountProvider = new DiffLineCountProvider(() => Module);
        _commitDataHeaderRenderer = new CommitDataHeaderRenderer(labelFormatter, _dateFormatter, headerRenderer, _linkFactory);

        using (Graphics g = CreateGraphics())
        {
            rtbRevisionHeader.Font = _commitDataHeaderRenderer.GetFont(g);
        }

        rtbRevisionHeader.SelectionTabs = [.. _commitDataHeaderRenderer.GetTabStops()];

        _rtbResizedSubscription = Observable
            .FromEventPattern<ContentsResizedEventHandler, ContentsResizedEventArgs>(
                h => rtbRevisionHeader.ContentsResized += h,
                h => rtbRevisionHeader.ContentsResized -= h)
            .Throttle(TimeSpan.FromMilliseconds(100))
            .ObserveOn(MainThreadScheduler.Instance)
            .Subscribe(eventPattern => TaskManager.HandleExceptions(() => rtbRevisionHeader_ContentsResized(eventPattern.EventArgs), Application.OnThreadException));
    }

    public void SetContextMenuStrip(ContextMenuStrip contextMenuStrip)
    {
        rtbRevisionHeader.ContextMenuStrip = contextMenuStrip;
    }

    public void ShowCommitInfo(GitRevision revision, IReadOnlyList<ObjectId>? children)
    {
        CancellationToken cancellationToken = _lineCountSequence.Next();

        this.InvokeAndForget(() =>
        {
            CommitData data = _commitDataManager.CreateFromRevision(revision, children);

            // Reserve the row while loading in order to not move the following rows later
            const string loadingPlaceholder = "…";
            bool showLineCount = AppSettings.ShowLineCountsInCommitInfo && !revision.IsArtificial;
            DiffLineCount? cachedLineCount = showLineCount ? _diffLineCountProvider.TryGetCachedCommitTotal(data.ObjectId) : null;
            ShowHeader(data, commitSize: showLineCount ? cachedLineCount?.ToString() ?? loadingPlaceholder : null);

            LoadAuthorImage(revision);

            if (showLineCount && cachedLineCount is null)
            {
                ThreadHelper.FileAndForget(() => LoadLineCountAsync(data));
            }
        });

        return;

        async Task LoadLineCountAsync(CommitData data)
        {
            // Avoid starting git for each commit while scrolling through the revision grid
            const int millisecondsDelay = 100;
            await Task.Delay(millisecondsDelay, cancellationToken);

            DiffLineCount? lineCount = await _diffLineCountProvider.GetCommitTotalAsync(data.ObjectId, cancellationToken);

            await this.SwitchToMainThreadAsync(cancellationToken);
            ShowHeader(data, lineCount?.ToString());
        }

        void ShowHeader(CommitData data, string? commitSize)
        {
            string header = _commitDataHeaderRenderer.Render(data, showRevisionsAsLinks: CommandClicked is not null, commitSize);

            rtbRevisionHeader.SuspendLayout();

            rtbRevisionHeader.Clear();
            rtbRevisionHeader.SetXHTMLText(header);

            rtbRevisionHeader.SelectionStart = 0; // scroll up
            rtbRevisionHeader.ScrollToCaret();    // scroll up

            rtbRevisionHeader.ResumeLayout(true);
        }
    }

    public string GetPlainText()
    {
        return _commitDataHeaderRenderer.GetPlainText(rtbRevisionHeader.GetPlainText());
    }

    private void LoadAuthorImage(GitRevision? revision)
    {
        bool showAvatar = AppSettings.ShowAuthorAvatarInCommitInfo;
        avatarControl.Visible = showAvatar;

        if (!showAvatar)
        {
            return;
        }

        if (revision is null)
        {
            avatarControl.LoadImage(null, null);
            return;
        }

        avatarControl.LoadImage(revision.AuthorEmail ?? revision.CommitterEmail, revision.Author ?? revision.Committer);
    }

    private void rtbRevisionHeader_ContentsResized(ContentsResizedEventArgs e)
    {
        rtbRevisionHeader.ClientSize = e.NewRectangle.Size;
    }

    private void rtbRevisionHeader_KeyDown(object sender, KeyEventArgs e)
    {
        if (!e.Control || e.KeyCode != Keys.C || sender is not RichTextBox rtb)
        {
            return;
        }

        // Override RichTextBox Ctrl-c handling to copy plain text
        ClipboardUtil.TrySetText(rtb.GetSelectionPlainText());
        e.Handled = true;
    }

    private void rtbRevisionHeader_LinkClicked(object sender, LinkClickedEventArgs e)
    {
        try
        {
            string? linkUri = rtbRevisionHeader.GetLink(e.LinkStart);
            _linkFactory.ExecuteLink(linkUri, commandEventArgs => CommandClicked?.Invoke(sender, commandEventArgs));
        }
        catch (Exception ex)
        {
            MessageBoxes.Show(this, ex.Message, TranslatedStrings.Error, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void rtbRevisionHeader_MouseDown(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.XButton1)
        {
            DoCommandClick("navigatebackward");
        }
        else if (e.Button == MouseButtons.XButton2)
        {
            DoCommandClick("navigateforward");
        }

        void DoCommandClick(string command)
        {
            CommandClicked?.Invoke(this, new CommandEventArgs(command, null));
        }
    }

    protected override void DisposeCustomResources()
    {
        try
        {
            _lineCountSequence.Dispose();
            _rtbResizedSubscription?.Dispose();

            base.DisposeCustomResources();
        }
        catch (InvalidOperationException)
        {
            // System.Reactive causes the app to fail with: 'Invoke or BeginInvoke cannot be called on a control until the window handle has been created.'
        }
    }
}
