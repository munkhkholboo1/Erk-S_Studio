using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ErkS.Platform.Contracts;
using ErkS.Platform.Core;
using ErkS.Platform.Core.ProjectTypes.Building.WorkingDrawings;
using ErkS.Platform.Core.ProjectTypes;
using ErkS.Platform.Pdf;
using Microsoft.Win32;

namespace ErkS.Studio;

/// <summary>Project-centric Erk-S Studio shell.</summary>
internal sealed partial class ShellView : IDisposable
{
    private enum StudioPage
    {
        Home,
        Projects,
        Companies,
        Foundation,
        Participants,
        Sources,
        Albums,
        Portfolio,
        Boards,
        Surveys,
        Research,
        Records,
        Reports,
        Archive,
    }

    private readonly AppState state = new();
    private readonly StudioAccountService account = new();
    private readonly StudioUpdateService productUpdates = new();
    private readonly CancellationTokenSource releaseListening = new();
    private string preparingUpdateVersion = "";
    private string? preparedUpdateStaging;
    private readonly StudioOperationDiagnosticLog operationDiagnosticLog = new();
    private readonly Dictionary<string, StudioOperationDiagnosticIdentity> operationDiagnosticIdentities =
        new(StringComparer.Ordinal);
    private readonly Grid contentHost = new();
    private readonly StackPanel navPanel = new();
    private readonly Dictionary<StudioPage, Border> navItems = [];
    private readonly Dictionary<StudioPage, UIElement> pages = [];
    private readonly TextBlock statusText = new();
    private readonly ProgressBar projectOpenProgressBar = new()
    {
        Height = 3,
        Minimum = 0,
        Maximum = 100,
        Foreground = StudioTheme.SuccessBrush,
        Background = Brushes.Transparent,
        Visibility = Visibility.Collapsed,
    };
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private StudioPage activePage = StudioPage.Projects;
    private bool projectWorkspaceOpen;
    private bool projectOpenInProgress;
    private int projectReplacedUiBindSuppressionDepth;

    // Project catalog
    private readonly ListView projectsList = new() { MinHeight = 360 };
    private readonly TextBlock projectsSummaryText = new();
    private readonly TextBox projectSearchBox = new() { Width = 248, ToolTip = "Төслүүдээс хайх" };
    private readonly TextBlock projectSearchHint = new() { Text = "Төсөл хайх", IsHitTestVisible = false };
    private readonly Border projectsEmptyState = new() { Visibility = Visibility.Collapsed };
    private readonly TextBlock projectsEmptyTitle = new();
    private readonly TextBlock projectsEmptyMessage = new();
    private readonly PdfPageImageCache projectThumbnailImages = new();
    private CancellationTokenSource? projectThumbnailLoadCancellation;
    private IReadOnlyList<ProjectRow> projectRows = Array.Empty<ProjectRow>();
    private string projectRefreshNotice = "";
    private readonly Grid accountAvatarHost = new() { Width = 34, Height = 34 };
    private readonly Image accountAvatarImage = new() { Width = 32, Height = 32, Stretch = Stretch.UniformToFill, Visibility = Visibility.Collapsed };
    private readonly TextBlock accountAvatarInitials = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        FontSize = 10,
        FontWeight = FontWeights.SemiBold,
        Foreground = StudioTheme.AccentSoftBrush,
    };
    private readonly TextBlock accountStatusText = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock accountLicenseText = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button accountButton = new()
    {
        Background = Brushes.Transparent,
        BorderThickness = new Thickness(0),
        Padding = new Thickness(0),
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        HorizontalAlignment = HorizontalAlignment.Stretch,
    };
    private readonly Button notificationsRailButton = StudioWidgets.CreateGlyphTextButton(
        "\uE7F4",
        "Мэдэгдэл",
        "Багийн урилга болон шийдвэр хүлээж буй хүсэлтүүд");
    private readonly TextBlock notificationsRailBadgeText = new()
    {
        FontSize = 8.5,
        FontWeight = FontWeights.Bold,
        Foreground = Brushes.White,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Border notificationsRailBadge = new()
    {
        MinWidth = 16,
        Height = 16,
        Padding = new Thickness(3, 0, 3, 0),
        CornerRadius = new CornerRadius(8),
        Background = StudioTheme.DangerBrush,
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Top,
        IsHitTestVisible = false,
        Visibility = Visibility.Collapsed,
    };
    private bool accountInitialized;

    // Until the saved sign-in has been tried, «nobody signed in» is not yet true: a seated machine
    // must not tell the other products «bot locked» in that moment (owner, 2026-10-26).
    private bool accountRestoreTried;

    /// <summary>
    /// Completed once the start-up session restore has finished and who is acting is known.
    /// Anything that asks «owner or bot?» on behalf of a request that can arrive at start-up
    /// (an Explorer verb starting Studio) waits for it - 2026-10-24 the sync dialog asked before
    /// the owner's session was back and told the owner they were the bot.
    /// </summary>
    private readonly TaskCompletionSource actingIdentityKnown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool accountAvatarLoading;
    private string loadedProfileImageKey = "";
    private string requestedProfileImageKey = "";
    private readonly Button productUpdateButton = StudioWidgets.CreateGlyphTextButton("\uE72C", "Шинэчлэлт", "Erk-S Studio шинэчлэлт шалгах");
    private readonly Border railUpdateRow = new();
    private readonly TextBlock railUpdateGlyph = new();
    private readonly TextBlock railUpdateText = new();
    private StudioUpdateLatestResponse? availableProductUpdate;
    private bool productUpdateCheckInProgress;

    // Studio left open for days never saw a new release (the owner's laptop stayed on 0.001.89
    // while 90-92 went out, 2026-10-26): asked again when the window comes forward, at most
    // every half hour - an event, not a timer.

    // Foundation: initiation basis
    private readonly TextBox projectNameBox = new();
    private readonly TextBox projectCodeBox = new();

    // The official ciphers and the sheet date are ENTERED, never derived: they
    // are issued outside Studio and printed on the sheet. Their corner-table
    // cells were drawn with labels and no values, on both this side and PFR's.
    private readonly TextBox generalDesignCipherBox = new();
    private readonly TextBox technicalDesignCipherBox = new();
    private readonly DatePicker sheetDatePicker = new();
    private readonly ComboBox projectTypeBox = new();
    private readonly ComboBox projectStageBox = new();
    private readonly ComboBox cornerTableBox = new();
    private readonly TextBlock cornerTableHint = StudioWidgets.CreateHint("");

    /// <summary>
    /// Things worth saying as a project opens, held until the code that opened
    /// it has finished writing its own status line over them.
    /// </summary>
    private readonly List<string> pendingOpenNotices = [];

    /// <summary>
    /// The workspace this shell has already reported waiting deliveries for.
    /// Counted by OPEN rather than by project id: the same project opened again
    /// is a new chance for a delivery to be waiting, and -1 is a value no epoch
    /// takes, so the first bind always reports.
    /// </summary>
    private long reportedDeliveriesForWorkspaceEpoch = -1;

    /// <summary>
    /// Why the assigned company's certificate and licence are missing, when
    /// they are. Blank when there is nothing to explain.
    /// </summary>
    private readonly TextBlock companyDocumentAvailabilityText = new();
    private readonly TextBox basisSourceBox = new();
    private readonly TextBox requestNumberBox = new();
    private readonly ComboBox clientTypeBox = new();
    private readonly TextBox clientNameBox = new();
    private readonly TextBox clientEmailBox = new();
    private readonly TextBox clientRepresentativePositionBox = new();
    private readonly TextBox clientRepresentativeNameBox = new();
    private FrameworkElement? clientNameRow;
    private TextBlock? clientNameLabel;
    private FrameworkElement? clientRepresentativePositionRow;
    private FrameworkElement? clientRepresentativeNameRow;
    private readonly Image clientLogoPreview = new()
    {
        Width = 112,
        Height = 64,
        Stretch = Stretch.Uniform,
        Visibility = Visibility.Collapsed,
    };
    private readonly TextBlock clientLogoText = new()
    {
        Foreground = StudioTheme.MutedTextBrush,
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Button clientChooseLogoButton = StudioWidgets.CreateButton("Лого сонгох");
    private readonly Button clientRemoveLogoButton = StudioWidgets.CreateButton("Лого арилгах");
    private string pendingClientLogoPath = "";
    private bool clientLogoRemovalPending;
    private bool clientEditorInitialized;
    private readonly TextBox siteAddressBox = new();

    /// <summary>The address as it will be PRINTED, shown so the two halves are visible together.</summary>
    private readonly TextBlock siteAddressComposed = StudioWidgets.CreateHint("");
    private readonly TextBox landReferenceBox = new();
    private readonly TextBox basisSourceOrganizationBox = new();
    private readonly TextBox basisSummaryBox = MultilineBox();
    private readonly TextBlock cloudLinkText = new() { TextWrapping = TextWrapping.Wrap };

    // Foundation: ATD
    private readonly TextBox atdNumberBox = new();
    private readonly TextBox atdAuthorityBox = new();
    private readonly TextBox atdStatusBox = new();
    private readonly TextBox atdSummaryBox = MultilineBox();
    private readonly ListView atdParticipantsList = new() { MinHeight = 140, MaxHeight = 260 };
    private readonly Button foundationEditButton = StudioWidgets.CreateGlyphTextButton(
        "\uE70F",
        "Засварлах",
        "Төслийн мэдээллийг засварлах");
    private readonly Button foundationSaveButton = StudioWidgets.CreateGlyphTextButton(
        "\uE74E",
        "Хадгалах",
        "Төслийн мэдээллийн өөрчлөлтийг хадгалах",
        primary: true);
    private readonly Button foundationCancelButton = StudioWidgets.CreateGlyphTextButton(
        "\uE711",
        "Болих",
        "Хадгалаагүй өөрчлөлтийг буцаах");
    private readonly Button participantsEditButton = StudioWidgets.CreateGlyphTextButton(
        "\uE70F",
        "Засварлах",
        "Төслийн оролцогчдын мэдээллийг засварлах");
    private readonly Button participantsSaveButton = StudioWidgets.CreateGlyphTextButton(
        "\uE74E",
        "Хадгалах",
        "Төслийн оролцогчдын өөрчлөлтийг хадгалах",
        primary: true);
    private readonly Button participantsCancelButton = StudioWidgets.CreateGlyphTextButton(
        "\uE711",
        "Болих",
        "Хадгалаагүй өөрчлөлтийг буцаах");
    private bool foundationEditMode;
    private bool foundationSaveInProgress;
    private string foundationEditBaseConcurrencyToken = "";

    // Foundation: assigned company snapshot
    private readonly TextBox companyDisplayNameBox = new();
    private readonly TextBox companyNameBox = new();
    private readonly TextBox companyRegistrationBox = new();
    private readonly TextBox companyOrganizationIdBox = new();
    private readonly TextBox companyShortNameBox = new();
    private readonly TextBox companyAddressBox = new();
    private readonly TextBox companyPhoneBox = new();
    private readonly TextBox companyEmailBox = new();
    private readonly TextBox companyWebSiteBox = new();
    private readonly TextBox companyLogoBox = new();
    private readonly TextBlock companyAssignmentText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock companyAssignmentPolicyText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button projectCompanyLibraryButton = StudioWidgets.CreateIconTextButton(
        "icon-company-library.svg",
        "Компанийн сан",
        "Төслийн зураг төслийн байгууллагын бүртгэлийг нээх");
    private readonly ListView participantsList = new() { MinHeight = 140, MaxHeight = 260 };
    private readonly TextBlock clientParticipantsSummaryText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock designParticipantsSummaryText = new() { TextWrapping = TextWrapping.Wrap };

    // Project sync / deliverables
    private readonly Button cloudSyncButton = StudioWidgets.CreateGlyphButton(
        "\uE753",
        "Cloud Sync");
    private Border? projectContextBlock;

    /// <summary>The cloud glyph on the project card - the thing that changes colour.</summary>
    private TextBlock? cloudStateGlyph;

    /// <summary>
    /// The counts under the cloud glyph, e.g. "3" or "3/1".
    ///
    /// Kept tiny and secondary on purpose: colour answers "is there anything to
    /// do", the number answers "how much", and the tooltip answers "what
    /// exactly". Loading the icon with all three would lose the glance.
    /// </summary>
    private readonly TextBlock cloudStateCount = new()
    {
        FontSize = 8.5,
        FontWeight = FontWeights.Bold,
        HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(0, -3, 0, 0),
    };
    private TextBlock? projectContextCodeText;
    private TextBlock? projectContextStageText;
    private bool syncInProgress;
    private bool syncPreparationInProgress;
    private readonly ListView reportsList = new() { MinHeight = 240 };
    private readonly ListView archiveList = new() { MinHeight = 240 };

    // Album workspace fields shared with ShellView.Workspaces.cs
    private readonly TextBox albumTitleBox = new();
    private Button? editSiteContextButton;
    private readonly CheckBox autoRebuildCheck = new()
    {
        Content = "Эх үүсвэр шинэчлэгдэхэд альбум автоматаар шинэчлэх",
        IsChecked = true,
    };
    private readonly TextBlock albumInfoText = new();

    /// <summary>
    /// What the last album decision was, in words - the one place the owner can
    /// read «it did not redraw» instead of inferring it from how long it felt.
    /// </summary>
    private readonly TextBlock albumDrawRecordText = new();
    /// <summary>
    /// The line under the product name, which says WHO IS ACTING.
    ///
    /// 🔴 IT USED TO READ «CLOUD ERA» IN EVERY STATE. The owner worked for hours
    /// believing they were themselves: this line said nothing either way and the
    /// account button carried THEIR name, while the machine was acting as a bot
    /// seat and the server refused them as one. «дээд талын логоны ард бот уу?
    /// үндсэн хэрэглэгч үү гэдгийг ялгадаг болгочих».
    /// </summary>
    private readonly TextBlock mastheadIdentityText = new()
    {
        Text = "CLOUD ERA",
        FontSize = 10,
        FontWeight = FontWeights.SemiBold,
    };

    private bool suppressAutomaticAlbumRebuild;
    private bool assetSourceChangePendingDuringSync;
    private readonly List<SheetPackageLoadResult> deferredPackageResults = [];
    private readonly StudioAlbumPreviewManifestCache albumPreviewManifest = new();
    private string? lastAlbumPath;
    private Exception? lastAlbumUpdateException;

    public UIElement Root { get; }

    /// <summary>
    /// Says that images are being prepared, and makes sure the sentence is SEEN.
    ///
    /// 🔴 SETTING THE TEXT IS NOT SHOWING IT. The preparation runs on this thread,
    /// so the window will not repaint again until it finishes - the status would
    /// appear only once the wait was over, which is exactly when it is useless. One
    /// render pass is pumped before the work starts.
    ///
    /// ⚠ THIS IS NOT A PROGRESS BAR AND DOES NOT PRETEND TO BE. Per-image progress
    /// needs the work off this thread; that is a bigger change and a separate
    /// decision. What this buys is the difference between «it hung» and «it is doing
    /// a thing, once» - and the second one is worth having on its own.
    /// </summary>
    private void AnnounceRasterPreparation(int images)
    {
        if (images <= 0)
            return;

        SetStatus(
            $"Харагдах байдлын {images} зургийг {AlbumRasterRule.DotsPerInch:0} dpi-д " +
            "бэлтгэж байна — энэ нь нэг удаагийн ажил, дараагийн build дээр давтагдахгүй.");

        try
        {
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                () => { },
                System.Windows.Threading.DispatcherPriority.Render);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or TaskCanceledException)
        {
            // No dispatcher to pump - a test, or a shutting-down window. The sentence
            // is set either way; only its immediate appearance is lost.
        }
    }

    public ShellView()
    {
        state.AnnounceRasterPreparation = AnnounceRasterPreparation;
        cloudSyncButton.Width = 40;
        cloudSyncButton.Height = 36;
        cloudSyncButton.Margin = new Thickness(8, 0, 0, 0);
        // 🔴 THE CLOUD ICON CARRIES THE STATE. The user asked for the cloud they
        // already had to be told apart by colour - «Үүлийг жоохон хөгжүүл» - and
        // a separate badge was built on the album toolbar instead. That toolbar
        // is the one they want SHORTER, so the badge was the opposite of the
        // request twice over. The colour lives here now, on the icon that was
        // always the right place for it.
        //
        // A flat accent fill would drown any state colour, so the button keeps
        // the panel background and the glyph itself is what changes.
        cloudSyncButton.Background = StudioTheme.PanelBrush;
        cloudSyncButton.BorderBrush = StudioTheme.BorderBrush;
        if (cloudSyncButton.Content is TextBlock cloudGlyph)
        {
            cloudGlyph.FontSize = 18;
            cloudStateGlyph = cloudGlyph;

            // The count sits UNDER the glyph, small. The colour is the first
            // signal and the number is the detail - loading the icon itself
            // with text would cost the glance the colour is there to give.
            var stacked = new Grid();
            stacked.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            stacked.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cloudSyncButton.Content = null;
            Grid.SetRow(cloudGlyph, 0);
            stacked.Children.Add(cloudGlyph);
            Grid.SetRow(cloudStateCount, 1);
            stacked.Children.Add(cloudStateCount);
            cloudSyncButton.Content = stacked;
        }
        // 🔴 THE CLOUD ICON IS THE ACTION. Not "sync", which was one third of
        // what a person wanting a current album actually needs - it now runs
        // every step: read this device's sources, redraw its own components if
        // they changed, give them to the cloud, take everyone else's, put the
        // page composition and order back in step, and report in numbers.
        //
        // The user asked four times for fewer things on the screen, and each
        // time the answer had been to add one. There is one now: the cloud they
        // already had. Its colour says whether it is worth pressing.
        cloudSyncButton.Click += async (_, _) => await RefreshAlbumAsync();

        // A seated machine opens into its bot tile rather than the shell. The
        // shell is built either way and sits behind the lock, so unlocking is
        // a matter of removing the cover instead of building the app twice.
        botLockHost = new Grid();
        botLockHost.Children.Add(BuildShell());
        var rootBorder = new Border
        {
            Background = StudioTheme.WindowBackgroundBrush,
            Child = botLockHost,
        };
        StudioTheme.ApplyToRoot(rootBorder);
        Root = rootBorder;
        // Before anything asks who this device is. A seated machine has no
        // owner session, and the registered fingerprint used to arrive only
        // through a path that required one.
        AdoptRegisteredDeviceKeyFingerprint();
        InstallBotLockIfSeated();

        // 🔴 COALESCED, AND THAT IS THE FIX FOR A HANG THAT ATE FIVE GIGABYTES.
        // This used to queue a fresh OnLibraryChanged for EVERY library change:
        // absorb ten packages and ten full album refreshes stack up, each one
        // rebuilding the whole album project once per list item and hashing
        // every visualisation file in full. The owner exported three sources at
        // once, the watcher absorbed the packages, and the queue filled faster
        // than it drained - CPU pinned on one core, memory climbing 475 MB →
        // 2.1 GB → 4.9 GB with no ceiling, because every waiting operation kept
        // its own object graph alive.
        //
        // Ten changes still need exactly ONE refresh: the handler reads the
        // library as it stands when it runs, so the tenth answer is the only
        // one anybody wanted. What arrives WHILE a refresh runs is remembered
        // and produces one more pass afterwards - dropping it would leave the
        // screen a version behind.
        state.Library.Changed += QueueLibraryRefresh;
        state.Intake.PackageProcessed += result => dispatcher.BeginInvoke(new Action(() => OnPackageProcessed(result)));
        state.VisualIntake.PackageProcessed += arrival =>
            dispatcher.BeginInvoke(new Action(() => OnVisualPackageProcessed(arrival)));
        state.Intake.IntakeError += message => dispatcher.BeginInvoke(new Action(() => SetStatus(message)));
        state.AssetSourcesChanged += () => dispatcher.BeginInvoke(new Action(OnAssetSourcesChanged));
        // A source whose watch never started receives nothing for ever, and it
        // used to do so without a word.
        state.SourceWatchFailed += (source, exception) => dispatcher.BeginInvoke(new Action(() =>
            SetStatus($"«{source.DisplayName}» эх үүсвэрийн хүлээн авалт эхлээгүй тул " +
                      $"шинэ багц ирэхийг мэдэхгүй: {exception.Message}")));
        state.ProjectReplaced += () =>
        {
            bool skipUiBind = Volatile.Read(ref projectReplacedUiBindSuppressionDepth) > 0;
            dispatcher.BeginInvoke(new Action(() =>
            {
                if (skipUiBind)
                    return;

                if (state.HasOpenProject)
                {
                    BindProjectToUi();
                }
                else
                {
                    boundAlbumProjectId = null;
                    lastAlbumPath = null;
                    ResetAlbumPreviewForProjectChange();
                }
            }));
        };
        account.StateChanged += () => dispatcher.BeginInvoke(new Action(UpdateAccountUi));
        // 🔴 A CLEARED LIBRARY READS EXACTLY LIKE AN EMPTY ONE. An identity change
        // empties it and re-registers the watchers without scanning, so from that moment
        // every local source reports «received: 0 sheet» and the album stops updating,
        // while deliveries go on landing on disk unread. The answer is the same background
        // rescan a project open does - on a worker, because the announcement arrives on
        // the UI thread and the scan is not cheap.
        state.SourceWatchersReset += () => dispatcher.BeginInvoke(new Action(() =>
        {
            if (state.HasOpenProject)
            {
                _ = RescanOpenedProjectPackagesAsync(
                    state.Project.ProjectId,
                    state.ProjectPath);
            }
        }));
        ((FrameworkElement)Root).Loaded += OnRootLoaded;
        StartBridge();
        UpdateAccountUi();
        SetStatus("Erk-S Studio бүртгэл болон лицензийг шалгаж байна...");
    }

    public void Dispose()
    {
        StopBridge();
        StopSsoHandoffRenewal();
        projectChatLoadCancellation?.Cancel();
        projectChatLoadCancellation?.Dispose();
        projectThumbnailLoadCancellation?.Cancel();
        projectThumbnailLoadCancellation?.Dispose();
        CancelVisualizationThumbnailLoading();
        albumPdfViewer.Dispose();
        state.Dispose();
        account.Dispose();
        releaseListening.Cancel();
        ApplyPreparedUpdateOnClose();
        productUpdates.Dispose();
        productCatalog.Dispose();
        siteImages.Dispose();
    }

    private UIElement BuildShell()
    {
        var root = new DockPanel();
        var status = StudioWidgets.CreateStatusBar(statusText);
        var footer = new StackPanel();
        footer.Children.Add(projectOpenProgressBar);
        footer.Children.Add(status);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        navPanel.Margin = new Thickness(12, 6, 12, 8);
        var railLayout = new DockPanel { Width = 216 };
        var brand = BuildBrandBlock();
        DockPanel.SetDock(brand, Dock.Top);
        railLayout.Children.Add(brand);
        var accountPanel = BuildAccountPanel();
        DockPanel.SetDock(accountPanel, Dock.Bottom);
        railLayout.Children.Add(accountPanel);
        railLayout.Children.Add(new ScrollViewer
        {
            Content = navPanel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });
        var rail = new Border
        {
            Background = StudioTheme.PanelBrush,
            BorderThickness = new Thickness(0),
            Child = railLayout,
        };
        DockPanel.SetDock(rail, Dock.Left);
        root.Children.Add(rail);

        pages[StudioPage.Home] = BuildHomePage();
        pages[StudioPage.Projects] = BuildProjectsPage();
        pages[StudioPage.Companies] = BuildCompaniesPage();
        pages[StudioPage.Foundation] = BuildFoundationPage();
        pages[StudioPage.Participants] = BuildParticipantsPage();
        pages[StudioPage.Sources] = BuildSourcesPage();
        pages[StudioPage.Albums] = BuildAlbumPage();
        pages[StudioPage.Portfolio] = BuildPortfolioPage();
        pages[StudioPage.Boards] = BuildBoardsPage();
        pages[StudioPage.Surveys] = BuildSurveysPage();
        pages[StudioPage.Research] = BuildResearchPage();
        pages[StudioPage.Records] = BuildRecordsPage();
        pages[StudioPage.Reports] = BuildReportsPage();
        pages[StudioPage.Archive] = BuildArchivePage();

        root.Children.Add(contentHost);
        var shell = new Grid();
        shell.Children.Add(root);
        UIElement chatWidget = BuildProjectChatWidget();
        Panel.SetZIndex(chatWidget, 1000);
        shell.Children.Add(chatWidget);
        shell.SizeChanged += (_, _) => RepositionProjectChatOverlay();
        RepositionProjectChatOverlay();
        RebuildNavigation();
        // The Studio opens on the Platform, not on a project list.
        SelectPage(StudioPage.Home);
        return shell;
    }

    private UIElement BuildBrandBlock()
    {
        var stack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        stack.Children.Add(new Image
        {
            Source = SvgIconLoader.TryLoad(StudioWidgets.GetAssetPath("logo-erks.svg")),
            Width = 30,
            Height = 30,
            Margin = new Thickness(0, 0, 10, 0),
        });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock
        {
            Text = "Erk-S Studio",
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextBrush,
        });
        words.Children.Add(mastheadIdentityText);
        stack.Children.Add(words);
        // The mark is the way back to the home page, the way a masthead is.
        var brand = new Border
        {
            Width = 216,
            Padding = new Thickness(18, 16, 14, 16),
            Margin = new Thickness(0, 0, 0, 8),
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Нүүр хуудас",
            Child = stack,
        };
        brand.MouseLeftButtonUp += (_, _) => SelectPage(StudioPage.Home);
        return brand;
    }

    private UIElement BuildAccountPanel()
    {
        accountStatusText.FontSize = 12.5;
        accountStatusText.FontWeight = FontWeights.SemiBold;
        accountStatusText.Foreground = StudioTheme.TextBrush;
        accountStatusText.TextTrimming = TextTrimming.CharacterEllipsis;
        accountStatusText.MaxWidth = 116;
        accountLicenseText.FontSize = 10.5;
        accountLicenseText.Foreground = StudioTheme.MutedTextBrush;
        accountLicenseText.TextTrimming = TextTrimming.CharacterEllipsis;
        accountLicenseText.MaxWidth = 116;
        accountButton.Margin = new Thickness(0);
        accountButton.VerticalAlignment = VerticalAlignment.Center;
        accountButton.Click += async (_, _) =>
        {
            // A seated machine holds NO owner session - entering bot state
            // erased the credential - so this used to answer every click with a
            // login dialog and never open the menu at all. That is the machine
            // with no way out of bot state: the exit lives in the menu, and the
            // menu could not be reached.
            if (!account.IsSignedIn && !SeatedAsBot)
            {
                await ToggleAccountAsync();
                return;
            }

            if (accountButton.ContextMenu is { } menu)
            {
                // Rebuilt on every open. Built once at start-up, it kept
                // whatever the seat state was at launch, so signing in as the
                // owner changed the rules and not the menu.
                PopulateAccountMenu(menu);
                menu.PlacementTarget = accountButton;
                menu.Placement = PlacementMode.Top;
                menu.IsOpen = true;
            }
        };
        notificationsRailButton.Margin = new Thickness(0);
        notificationsRailButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        notificationsRailButton.Click += async (_, _) => await ShowNotificationsAsync();
        notificationsRailBadge.Child = notificationsRailBadgeText;

        var details = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
        };
        details.Children.Add(accountStatusText);
        details.Children.Add(accountLicenseText);

        var row = new DockPanel { LastChildFill = true };
        var avatar = BuildAccountAvatar();
        DockPanel.SetDock(avatar, Dock.Left);
        row.Children.Add(avatar);
        var chevron = new TextBlock
        {
            Text = "\uE70D",
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 10,
            Foreground = StudioTheme.MutedTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 2, 0),
        };
        DockPanel.SetDock(chevron, Dock.Right);
        row.Children.Add(chevron);
        row.Children.Add(details);
        accountButton.Content = row;

        var accountMenu = new ContextMenu { MinWidth = 190 };
        PopulateAccountMenu(accountMenu);
        accountButton.ContextMenu = accountMenu;
        var accountPanel = new StackPanel();
        // The rail is on screen whatever page is open, so this is the one place
        // a waiting update can be seen from the home page and from inside a
        // project alike. It used to live only in the project list's header.
        accountPanel.Children.Add(BuildRailUpdateRow());
        var notificationHost = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        notificationHost.Children.Add(notificationsRailButton);
        notificationHost.Children.Add(notificationsRailBadge);
        accountPanel.Children.Add(notificationHost);
        accountPanel.Children.Add(accountButton);
        return new Border
        {
            BorderThickness = new Thickness(0),
            Padding = new Thickness(14, 12, 10, 12),
            Child = accountPanel,
        };
    }

    /// <summary>
    /// The rail's own update row. Quiet while the build is current - a line
    /// that offers to check - and unmistakable once a version is waiting, so
    /// nobody has to walk to the project list to find out.
    /// </summary>
    private UIElement BuildRailUpdateRow()
    {
        railUpdateRow.Margin = new Thickness(0, 0, 0, 8);
        railUpdateRow.Padding = new Thickness(10, 7, 10, 7);
        railUpdateRow.CornerRadius = new CornerRadius(6);
        railUpdateRow.Cursor = System.Windows.Input.Cursors.Hand;
        railUpdateRow.MouseLeftButtonUp += async (_, _) =>
            await CheckForProductUpdateAsync(interactive: true);

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        railUpdateGlyph.FontFamily = new FontFamily("Segoe MDL2 Assets");
        railUpdateGlyph.FontSize = 13;
        railUpdateGlyph.VerticalAlignment = VerticalAlignment.Center;
        railUpdateGlyph.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(railUpdateGlyph);
        railUpdateText.FontSize = 11.5;
        railUpdateText.VerticalAlignment = VerticalAlignment.Center;
        railUpdateText.TextTrimming = TextTrimming.CharacterEllipsis;
        railUpdateText.MaxWidth = 168;
        row.Children.Add(railUpdateText);
        railUpdateRow.Child = row;

        RefreshProductUpdateIndicator();
        return railUpdateRow;
    }

    /// <summary>
    /// Puts the update state on both the rail and the project list's button,
    /// from one description of that state, so the two cannot disagree.
    /// </summary>
    private void RefreshProductUpdateIndicator()
    {
        if (productUpdateCheckInProgress)
        {
            railUpdateRow.Background = Brushes.Transparent;
            railUpdateGlyph.Text = "";
            railUpdateGlyph.Foreground = StudioTheme.MutedTextBrush;
            railUpdateText.Text = "Шалгаж байна…";
            railUpdateText.Foreground = StudioTheme.MutedTextBrush;
            railUpdateText.FontWeight = FontWeights.Normal;
            railUpdateRow.ToolTip = "Erk-S Studio шинэчлэлт шалгаж байна";
            return;
        }

        if (availableProductUpdate?.IsUpdateAvailable == true)
        {
            string version = (availableProductUpdate.Version ?? "").Trim();
            railUpdateRow.Background = StudioTheme.AccentBrush;
            railUpdateGlyph.Text = "";
            railUpdateGlyph.Foreground = Brushes.White;
            railUpdateText.Text = version.Length == 0
                ? "Шинэ хувилбар бэлэн"
                : "Шинэ хувилбар " + version;
            railUpdateText.Foreground = Brushes.White;
            railUpdateText.FontWeight = FontWeights.SemiBold;
            railUpdateRow.ToolTip = $"Erk-S Studio {version} татаж суулгах";
            return;
        }

        railUpdateRow.Background = Brushes.Transparent;
        railUpdateGlyph.Text = "";
        railUpdateGlyph.Foreground = StudioTheme.MutedTextBrush;
        railUpdateText.Text = "Шинэчлэлт алга";
        railUpdateText.Foreground = StudioTheme.MutedTextBrush;
        railUpdateText.FontWeight = FontWeights.Normal;
        railUpdateRow.ToolTip = "Erk-S Studio шинэчлэлт шалгах";
    }

    private async Task ToggleAccountAsync()
    {
        if (!EnsureWorkspaceLifecycleChangeAllowed())
            return;
        if (account.IsSignedIn)
        {
            try
            {
                if (state.HasOpenProject)
                    state.CloseProject();
                account.SignOut();
                // StateChanged is dispatched asynchronously; clear the source
                // runtime binding synchronously before another local project
                // can be opened under a stale account.
                UpdateAccountUi();
                projectWorkspaceOpen = false;
                RebuildNavigation();
                await RefreshProjectsAsync();
            }
            catch (Win32Exception exception)
            {
                SetStatus("Гарах үйлдэл дууссангүй: " + exception.Message);
            }
            return;
        }

        // 🔴 ON A SEATED MACHINE THE PLAIN «Нэвтрэх» IS THE SAME DOOR. It used
        // to sign in and stop there, leaving the bot token in hand and the seat's
        // assignments, scopes and member line cached - and then the COMPLETE door
        // vanished from the menu, because an owner session was now held. The
        // person who picked the more familiar word met yesterday's trap wearing a
        // new face, and a way back that takes two unobvious steps is not an answer
        // to somebody who lost a day to exactly this.
        //
        // Nothing is taken away and no new behaviour is added: the wrong branch
        // stops existing. Where the machine is NOT seated this is the sign-in it
        // has always been.
        if (StudioSignInRoute.GoesThroughTheSeatedOwnerDoor(SeatedAsBot, account.IsSignedIn))
        {
            await VerifyOwnerOnSeatedDeviceAsync();
            return;
        }

        await EnsureSignedInAsync();
    }

    private StudioOperationContext CaptureOperationContext() =>
        StudioOperationContext.Capture(
            state.HasOpenProject,
            state.HasOpenProject ? state.Project : null,
            state.ProjectPath,
            account.Current,
            state.WorkspaceEpoch,
            account.SessionEpoch);

    private bool IsOperationContextCurrent(
        StudioOperationContext context) =>
        context.Matches(
            state.HasOpenProject,
            state.HasOpenProject ? state.Project : null,
            state.ProjectPath,
            account.Current,
            state.WorkspaceEpoch,
            account.SessionEpoch);

    private void RequireOperationContext(
        StudioOperationContext context,
        string operation)
    {
        if (!IsOperationContextCurrent(context))
            throw new StudioOperationContextChangedException(operation);
    }

    private void RequireCloudSyncContext(
        StudioOperationContext context,
        long sourceSnapshotVersion,
        string operation)
    {
        RequireOperationContext(context, operation);
        StudioSourceSyncSnapshotGuard.Require(
            state.Library,
            sourceSnapshotVersion,
            operation);
    }

    private bool EnsureWorkspaceLifecycleChangeAllowed()
    {
        StudioWorkspaceLifecycleDecision decision =
            CurrentWorkspaceLifecycleDecision();
        if (decision.Allowed)
            return true;

        SetStatus(
            decision.Message +
            $" [reason: {decision.ReasonCode}]");
        return false;
    }

    private StudioWorkspaceLifecycleDecision
        CurrentWorkspaceLifecycleDecision() =>
        StudioWorkspaceLifecyclePolicy.Evaluate(
            new StudioWorkspaceLifecycleActivity(
                ProjectOpen: projectOpenInProgress,
                ProjectAccessRefresh: refreshingCurrentProjectAccess,
                SyncPreparation: syncPreparationInProgress,
                Sync: syncInProgress,
                SourceRefresh: sourceRefreshInProgress,
                SourceRemoval: sourceRemovalInProgress,
                CompanySave: companySaveInProgress,
                FoundationSave: foundationSaveInProgress,
                RelationshipMutation:
                    sourceRelationshipMutationInProgress ||
                    assigningProjectArchitect ||
                    updatingTeamMemberRoles,
                ChatSend: projectChatSendInProgress));

    private void RebuildNavigation()
    {
        navPanel.Children.Clear();
        navItems.Clear();
        AddNavItem(StudioPage.Projects, "Төслүүд", "icon-projects.svg");
        AddNavItem(StudioPage.Companies, "Компани", "icon-companies.svg");
        if (!projectWorkspaceOpen || !state.HasOpenProject)
        {
            UpdateProjectChatWidgetVisibility();
            HighlightActiveNavItem();
            return;
        }

        navPanel.Children.Add(BuildProjectContextBlock());
        AddNavItem(StudioPage.Foundation, "Төслийн мэдээлэл", "icon-foundation.svg");
        AddNavItem(StudioPage.Participants, "Оролцогчид", "icon-participants.svg");
        AddNavItem(StudioPage.Sources, ProjectSurfaceLabel("sources", "Эх үүсвэр"), "icon-sources.svg");
        AddNavItem(StudioPage.Albums, ProjectSurfaceLabel("albums", "Альбум"), "icon-albums.svg");
        AddNavItem(StudioPage.Portfolio, ProjectSurfaceLabel("portfolio", "Портфолио"), "icon-portfolio.svg");
        AddNavItem(StudioPage.Boards, ProjectSurfaceLabel("boards", "Самбар"), "icon-boards.svg");
        AddNavItem(StudioPage.Surveys, ProjectSurfaceLabel("surveys", "Санал асуулга"), "icon-surveys.svg");
        if (ProjectOwnsGeneralPlanLibraries())
        {
            AddNavItem(StudioPage.Research, ProjectSurfaceLabel("research", "Судалгаа"), "icon-research.svg");
            AddNavItem(StudioPage.Records, ProjectSurfaceLabel("records", "Бичиг баримт"), "icon-records.svg");
        }
        AddNavItem(StudioPage.Reports, ProjectSurfaceLabel("reports", "Тайлан"), "icon-reports.svg");
        AddNavItem(StudioPage.Archive, ProjectSurfaceLabel("archive", "Архив"), "icon-archive.svg");
        UpdateProjectChatWidgetVisibility();
        HighlightActiveNavItem();
    }

    private string ProjectSurfaceLabel(string sectionId, string fallback)
    {
        ProjectServerSurfaceSection? section = state.Project.Cloud.ServerSnapshot.Surface.Sections
            .FirstOrDefault(item => item.Id.Equals(sectionId, StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrWhiteSpace(section?.Label) ? fallback : section.Label.Trim();
    }

    private UIElement BuildProjectContextBlock()
    {
        if (projectContextBlock is not null)
        {
            projectContextCodeText!.Text = state.Project.Code;
            projectContextStageText!.Text = ProjectStageLabel(state.Project.Identity.StageName);
            return projectContextBlock;
        }

        var stack = new StackPanel();
        projectContextCodeText = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        projectContextStageText = new TextBlock
        {
            FontSize = 10.5,
            Foreground = StudioTheme.MutedTextBrush,
        };
        projectContextCodeText.Text = state.Project.Code;
        projectContextStageText.Text = ProjectStageLabel(state.Project.Identity.StageName);
        stack.Children.Add(projectContextCodeText);
        stack.Children.Add(projectContextStageText);
        var content = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(cloudSyncButton, Dock.Right);
        content.Children.Add(cloudSyncButton);
        content.Children.Add(stack);
        projectContextBlock = new Border
        {
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 8, 0, 8),
            Background = StudioTheme.PanelAltBrush,
            CornerRadius = new CornerRadius(StudioTheme.CornerRadius),
            Child = content,
        };
        return projectContextBlock;
    }

    private void AddNavItem(StudioPage page, string label, string iconAsset)
    {
        // 🔴 A BOT IS ANOTHER USER, NOT A LOCKED-DOWN OWNER. The owner cut a whole
        // device-lock design down to this: «Компани болон төслийн мэдээлэл нь л
        // харагдахгүй. Нэг үгээр бол өөр хэрэглэгч шиг л байна.»
        //
        // Asked at the ONE place every navigation entry is built, so a page added
        // later cannot slip past by forgetting to ask.
        if (!StudioBotSurfaceVisibility.IsVisible(ActingAsBot, page.ToString()))
            return;

        var stack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        stack.Children.Add(new Image
        {
            Source = SvgIconLoader.TryLoad(StudioWidgets.GetAssetPath(iconAsset)),
            Width = 19,
            Height = 19,
            Margin = new Thickness(0, 0, 11, 0),
        });
        stack.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 13,
            Foreground = StudioTheme.MutedTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
        });
        var item = new Border
        {
            MinHeight = 42,
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 0, 0, 3),
            CornerRadius = new CornerRadius(StudioTheme.CornerRadius),
            Background = Brushes.Transparent,
            Child = stack,
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        item.MouseLeftButtonUp += (_, _) => SelectPage(page);
        item.MouseEnter += (_, _) =>
        {
            if (activePage != page)
            {
                item.Background = StudioTheme.PanelAltBrush;
            }
        };
        item.MouseLeave += (_, _) =>
        {
            if (activePage != page)
            {
                item.Background = Brushes.Transparent;
            }
        };
        navItems[page] = item;
        navPanel.Children.Add(item);
    }

    /// <summary>
    /// Marks the page the shell is on.
    ///
    /// 🔴 EXTRACTED BECAUSE A REBUILD LOST IT. RebuildNavigation makes fresh
    /// Borders, all of them transparent, so every rebuild that was not immediately
    /// followed by SelectPage left the shell looking as though no page were open -
    /// including the sign-out path, which has rebuilt the navigation all along.
    /// Reading activePage rather than taking a parameter is what lets a rebuild
    /// restore the highlight without going through SelectPage, whose job includes
    /// closing projects.
    /// </summary>
    private void HighlightActiveNavItem()
    {
        foreach (var (candidate, item) in navItems)
        {
            var isActive = candidate == activePage;
            item.Background = isActive
                ? new SolidColorBrush(Color.FromArgb(70, StudioTheme.AccentColor.R, StudioTheme.AccentColor.G, StudioTheme.AccentColor.B))
                : Brushes.Transparent;
            if (item.Child is StackPanel stack && stack.Children[1] is TextBlock label)
            {
                label.Foreground = isActive ? StudioTheme.TextBrush : StudioTheme.MutedTextBrush;
                label.FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }
    }

    private void SelectPage(StudioPage page)
    {
        var previousPage = activePage;
        if (page == StudioPage.Projects && projectWorkspaceOpen)
        {
            if (!EnsureWorkspaceLifecycleChangeAllowed())
                return;
            projectWorkspaceOpen = false;
            state.CloseProject();
            RefreshProjects();
            RebuildNavigation();
        }
        if (page is not StudioPage.Home and not StudioPage.Projects and not StudioPage.Companies &&
            !state.HasOpenProject)
        {
            return;
        }

        activePage = page;
        contentHost.Children.Clear();
        contentHost.Children.Add(pages[page]);
        if (page == StudioPage.Home)
            _ = EnsureHomeCatalogAsync();
        if (page == StudioPage.Foundation)
        {
            // Coming back to the team means looking at the dots, and what is on
            // screen may have been fetched a while ago. Ask now rather than
            // waiting out the timer with stale answers on display.
            lastPresenceFetchUtc = DateTimeOffset.MinValue;
            _ = RefreshTeamPresenceIfVisibleAsync();
        }
        HighlightActiveNavItem();

        if (page == StudioPage.Albums)
        {
            RefreshAlbumWorkspace(selectItemKey: selectedAlbumWorkspaceKey);
            RefreshAlbumPagePreview();

            // The cheap cloud check, run where the answer is about to be looked
            // at. Usually a conditional GET that comes back 304 with no body;
            // where no token is held it reads the project record in full. Either
            // way it is the project JSON and never the canonical album PDF,
            // which is the 27.6 MB this is here to avoid fetching.
            //
            // Wrapped, because an unhandled exception in an async void lambda
            // takes the process down. A failed check must colour the indicator
            // grey, not close the application.
            if (previousPage != StudioPage.Albums)
            {
                dispatcher.BeginInvoke(
                    new Action(async () =>
                    {
                        try
                        {
                            await ProbeCloudAlbumAsync();
                        }
                        catch (Exception exception)
                        {
                            RecordCloudProbeFailure(exception);
                        }

                        RefreshCloudAlbumIndicator();
                    }),
                    DispatcherPriority.Background);
            }
            // 🔴 OPENING THE ALBUM PAGE USED TO REDRAW THE ALBUM. The owner ruled
            // that out by name - «төсөл нээгдэх үед заавал шинээр бүтээх ямар
            // хэрэг байна вэ?» - and the album that is already on disk is what
            // this page shows.
        }
        else if (page == StudioPage.Sources)
        {
            RefreshSourceWorkspace();
        }
        else if (page is StudioPage.Research or StudioPage.Records)
        {
            RefreshProjectLibraries();
        }
        else if (page == StudioPage.Portfolio)
        {
            RefreshPortfolio();
        }
        else if (page == StudioPage.Boards)
        {
            RefreshBoards();
        }
        else if (page == StudioPage.Surveys)
        {
            // 🔴 CODE EXISTS, NOBODY CALLS IT - and this is the shape it took: the survey
            // list, its detail panel and even the «pick a survey» hint were all built and
            // all reachable, and the only caller was the «new survey» button. So opening
            // the page on a project that had no survey yet showed an EMPTY PANE with no
            // explanation - not a bug in any rule, just a telephone line never connected.
            RefreshSurveyWorkspace();
        }
        else if (page == StudioPage.Companies)
        {
            _ = RefreshCompaniesAsync();
        }
        else if (page == StudioPage.Participants)
        {
            RefreshParticipantGroupSummaries();
            RefreshParticipantsList(refreshCloud: true);
        }
        else if (page is StudioPage.Reports or StudioPage.Archive)
        {
            RefreshReportsAndArchive();
        }

        UpdateProjectChatPresentationForPage();
    }

    private UIElement BuildProjectsPage()
    {
        var root = new DockPanel
        {
            Margin = new Thickness(30, 26, 30, 22),
            Background = StudioTheme.WindowBackgroundBrush,
        };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 28) };
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var create = StudioWidgets.CreateGlyphTextButton("\uE710", "Шинэ төсөл", primary: true);
        create.Click += async (_, _) => await CreateProjectAsync();
        var refresh = StudioWidgets.CreateGlyphButton("\uE895", "Төслийн жагсаалтыг шинэчлэх");
        refresh.Click += async (_, _) => await RefreshProjectsAsync();
        notificationsButton.Click += async (_, _) => await ShowNotificationsAsync();
        projectLifecycleButton.Click += async (_, _) => await RunSelectedProjectLifecycleActionAsync();
        productUpdateButton.Click += async (_, _) => await CheckForProductUpdateAsync(interactive: true);
        actions.Children.Add(create);
        actions.Children.Add(productUpdateButton);
        DockPanel.SetDock(actions, Dock.Right);
        header.Children.Add(actions);
        var title = new StackPanel();
        title.Children.Add(new TextBlock
        {
            Text = "Төслүүд",
            FontSize = 24,
            FontWeight = FontWeights.SemiBold,
            Foreground = StudioTheme.TextBrush,
        });
        title.Children.Add(new TextBlock
        {
            Text = "Cloud ERA болон энэ төхөөрөмж дээрх ажлын орчин",
            FontSize = 12.5,
            Foreground = StudioTheme.MutedTextBrush,
            Margin = new Thickness(0, 5, 0, 0),
        });
        header.Children.Add(title);
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        UIElement banner = BuildProjectBrowserBanner();
        DockPanel.SetDock(banner, Dock.Top);
        root.Children.Add(banner);

        var section = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var search = BuildProjectSearchBox();
        DockPanel.SetDock(search, Dock.Right);
        section.Children.Add(search);
        var sectionTitle = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        projectsSectionHeading.Text = "Сүүлийн төслүүд";
        projectsSectionHeading.FontSize = 15;
        projectsSectionHeading.FontWeight = FontWeights.SemiBold;
        projectsSectionHeading.Foreground = StudioTheme.TextBrush;
        projectsSectionHeading.VerticalAlignment = VerticalAlignment.Center;
        sectionTitle.Children.Add(projectsSectionHeading);
        projectsSummaryText.Foreground = StudioTheme.MutedTextBrush;
        projectsSummaryText.FontSize = 12;
        projectsSummaryText.Margin = new Thickness(10, 1, 0, 0);
        projectsSummaryText.VerticalAlignment = VerticalAlignment.Center;
        sectionTitle.Children.Add(projectsSummaryText);
        // A DockPanel gives its last child the remaining space, so everything
        // docked must be added before the part that fills.
        DockPanel.SetDock(projectBrowserLayoutButton, Dock.Right);
        section.Children.Add(projectBrowserLayoutButton);
        DockPanel.SetDock(refresh, Dock.Right);
        section.Children.Add(refresh);
        section.Children.Add(sectionTitle);
        DockPanel.SetDock(section, Dock.Top);
        root.Children.Add(section);

        projectsList.Background = Brushes.Transparent;
        projectsList.BorderThickness = new Thickness(0);
        projectsList.Padding = new Thickness(0);
        projectsList.HorizontalContentAlignment = HorizontalAlignment.Left;
        projectsList.ItemsPanel = CreateProjectItemsPanel();
        projectsList.ItemContainerStyle = CreateProjectCardItemStyle();
        projectsList.ItemTemplateSelector = new ProjectBrowserTemplateSelector
        {
            FolderTemplate = CreateProjectFolderTemplate(),
            CardTemplate = CreateProjectCardTemplate(),
            ListRowTemplate = CreateProjectListRowTemplate(),
            UsesListLayout = () => projectBrowserListLayout,
        };
        InitializeProjectBrowser();
        ScrollViewer.SetHorizontalScrollBarVisibility(projectsList, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(projectsList, ScrollBarVisibility.Auto);
        projectsList.MouseDoubleClick += async (_, args) =>
        {
            // Opens the row the double-click landed ON. It used to open the
            // SELECTED row, and a ListView raises this event for a click
            // anywhere inside it - the space beside the last card, a stage
            // heading, the scroll bar - so clicking about the catalogue opened
            // whatever had been selected earlier. Landing on nothing now opens
            // nothing.
            switch (StudioProjectListGesture.ItemUnder(projectsList, args.OriginalSource))
            {
                case ProjectFolderRow folder:
                    args.Handled = true;
                    EnterProjectFolder(folder);
                    break;
                case ProjectRow row:
                    args.Handled = true;
                    await OpenProjectRowAsync(row);
                    break;
            }
        };
        projectsList.SelectionChanged += (_, _) => UpdateSelectedProjectLifecycleAction();
        projectsList.KeyDown += async (_, args) =>
        {
            if (args.Key != System.Windows.Input.Key.Enter)
            {
                return;
            }

            args.Handled = true;
            await OpenSelectedProjectAsync();
        };
        var projectContent = new Grid();
        projectContent.Children.Add(projectsList);
        BuildProjectsEmptyState();
        projectContent.Children.Add(projectsEmptyState);
        root.Children.Add(projectContent);
        return root;
    }

    private UIElement BuildProjectSearchBox()
    {
        projectSearchBox.Padding = new Thickness(32, 5, 10, 5);
        projectSearchBox.TextChanged += (_, _) =>
        {
            projectSearchHint.Visibility = string.IsNullOrWhiteSpace(projectSearchBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
            ApplyProjectFilter();
        };
        projectSearchHint.Foreground = StudioTheme.FaintTextBrush;
        projectSearchHint.VerticalAlignment = VerticalAlignment.Center;
        projectSearchHint.Margin = new Thickness(32, 0, 8, 0);

        var search = new Grid { Width = 248 };
        search.Children.Add(projectSearchBox);
        search.Children.Add(new TextBlock
        {
            Text = "\uE721",
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 14,
            Foreground = StudioTheme.MutedTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(11, 0, 0, 0),
            IsHitTestVisible = false,
        });
        search.Children.Add(projectSearchHint);
        return search;
    }

    private void BuildProjectsEmptyState()
    {
        var content = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = 360,
        };
        content.Children.Add(new Image
        {
            Source = SvgIconLoader.TryLoad(StudioWidgets.GetAssetPath("logo-erks.svg")),
            Width = 48,
            Height = 48,
            Opacity = 0.28,
            Margin = new Thickness(0, 0, 0, 14),
        });
        projectsEmptyTitle.FontSize = 15;
        projectsEmptyTitle.FontWeight = FontWeights.SemiBold;
        projectsEmptyTitle.Foreground = StudioTheme.TextBrush;
        projectsEmptyTitle.HorizontalAlignment = HorizontalAlignment.Center;
        content.Children.Add(projectsEmptyTitle);
        projectsEmptyMessage.FontSize = 12;
        projectsEmptyMessage.Foreground = StudioTheme.MutedTextBrush;
        projectsEmptyMessage.TextAlignment = TextAlignment.Center;
        projectsEmptyMessage.TextWrapping = TextWrapping.Wrap;
        projectsEmptyMessage.Margin = new Thickness(0, 6, 0, 0);
        content.Children.Add(projectsEmptyMessage);
        projectsEmptyState.Child = content;
    }

    private static ItemsPanelTemplate CreateProjectItemsPanel()
    {
        var template = new ItemsPanelTemplate();
        var panel = new FrameworkElementFactory(typeof(WrapPanel));
        panel.SetValue(WrapPanel.OrientationProperty, Orientation.Horizontal);
        panel.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        template.VisualTree = panel;
        return template;
    }

    private static Style CreateProjectCardItemStyle()
    {
        var style = new Style(typeof(ListViewItem));
        style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 292d));
        style.Setters.Add(new Setter(FrameworkElement.HeightProperty, 282d));
        style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 0, 16, 16)));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.BackgroundProperty, StudioTheme.PanelBrush));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        style.Setters.Add(new Setter(FrameworkElement.CursorProperty, System.Windows.Input.Cursors.Hand));

        var template = new ControlTemplate(typeof(ListViewItem));
        var border = new FrameworkElementFactory(typeof(Border), "CardBorder");
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(Control.Background))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
        });
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding(nameof(Control.BorderBrush))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
        });
        border.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding(nameof(Control.BorderThickness))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
        });
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetBinding(ContentPresenter.ContentProperty, new System.Windows.Data.Binding(nameof(ContentControl.Content))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
        });
        presenter.SetBinding(ContentPresenter.ContentTemplateProperty, new System.Windows.Data.Binding(nameof(ContentControl.ContentTemplate))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
        });
        // Without the selector the card falls back to ToString() the moment the
        // list shows more than one kind of row.
        presenter.SetBinding(ContentPresenter.ContentTemplateSelectorProperty, new System.Windows.Data.Binding(nameof(ContentControl.ContentTemplateSelector))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
        });
        border.AppendChild(presenter);
        template.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, StudioTheme.BorderHoverBrush, "CardBorder"));
        hover.Setters.Add(new Setter(Border.BackgroundProperty, StudioTheme.PanelAltBrush, "CardBorder"));
        template.Triggers.Add(hover);
        var selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        selected.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(30, 49, 70)), "CardBorder"));
        template.Triggers.Add(selected);
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        return style;
    }

    private DataTemplate CreateProjectCardTemplate()
    {
        var template = new DataTemplate(typeof(ProjectRow));
        var root = new FrameworkElementFactory(typeof(StackPanel));

        var preview = new FrameworkElementFactory(typeof(Border));
        preview.SetValue(FrameworkElement.HeightProperty, 158d);
        preview.SetValue(Border.BackgroundProperty, StudioTheme.InputBrush);
        preview.SetValue(Border.CornerRadiusProperty, new CornerRadius(7, 7, 0, 0));
        preview.SetValue(Border.ClipToBoundsProperty, true);
        var previewGrid = new FrameworkElementFactory(typeof(Grid));
        var placeholder = new FrameworkElementFactory(typeof(Image));
        placeholder.SetValue(Image.SourceProperty, SvgIconLoader.TryLoad(StudioWidgets.GetAssetPath("logo-erks.svg")));
        placeholder.SetValue(FrameworkElement.WidthProperty, 54d);
        placeholder.SetValue(FrameworkElement.HeightProperty, 54d);
        placeholder.SetValue(UIElement.OpacityProperty, 0.16d);
        placeholder.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        placeholder.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        previewGrid.AppendChild(placeholder);
        var thumbnail = new FrameworkElementFactory(typeof(Image));
        thumbnail.SetBinding(Image.SourceProperty, new System.Windows.Data.Binding(nameof(ProjectRow.ThumbnailSource)));
        thumbnail.SetValue(Image.StretchProperty, Stretch.Uniform);
        thumbnail.SetValue(FrameworkElement.MarginProperty, new Thickness(10));
        previewGrid.AppendChild(thumbnail);
        var sourceBadge = new FrameworkElementFactory(typeof(Border));
        sourceBadge.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(210, 24, 27, 32)));
        sourceBadge.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        sourceBadge.SetValue(Border.PaddingProperty, new Thickness(7, 3, 7, 3));
        sourceBadge.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        sourceBadge.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Top);
        sourceBadge.SetValue(FrameworkElement.MarginProperty, new Thickness(10));
        var sourceText = new FrameworkElementFactory(typeof(TextBlock));
        sourceText.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(ProjectRow.PreviewLabel)));
        sourceText.SetValue(TextBlock.FontSizeProperty, 9.5d);
        sourceText.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        sourceText.SetValue(TextBlock.ForegroundProperty, StudioTheme.AccentSoftBrush);
        sourceBadge.AppendChild(sourceText);
        previewGrid.AppendChild(sourceBadge);
        previewGrid.AppendChild(CreateProjectMenuGlyph(transparent: false));
        preview.AppendChild(previewGrid);
        root.AppendChild(preview);

        var details = new FrameworkElementFactory(typeof(StackPanel));
        details.SetValue(FrameworkElement.MarginProperty, new Thickness(14, 12, 14, 14));
        var code = new FrameworkElementFactory(typeof(TextBlock));
        code.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(ProjectRow.Code)));
        code.SetValue(TextBlock.FontSizeProperty, 10.5d);
        code.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        code.SetValue(TextBlock.ForegroundProperty, StudioTheme.AccentSoftBrush);
        code.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 0, 5));
        details.AppendChild(code);
        var name = new FrameworkElementFactory(typeof(TextBlock));
        name.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(ProjectRow.Name)));
        name.SetValue(TextBlock.FontSizeProperty, 14d);
        name.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        name.SetValue(TextBlock.ForegroundProperty, StudioTheme.TextBrush);
        name.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        name.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        name.SetValue(FrameworkElement.HeightProperty, 39d);
        details.AppendChild(name);
        var company = new FrameworkElementFactory(typeof(TextBlock));
        company.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(ProjectRow.CompanyLabel)));
        company.SetValue(TextBlock.FontSizeProperty, 11.5d);
        company.SetValue(TextBlock.ForegroundProperty, StudioTheme.MutedTextBrush);
        company.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        company.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 5, 0, 0));
        details.AppendChild(company);

        var footer = new FrameworkElementFactory(typeof(DockPanel));
        footer.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 11, 0, 0));
        var connection = new FrameworkElementFactory(typeof(TextBlock));
        connection.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(ProjectRow.Connection)));
        connection.SetValue(TextBlock.FontSizeProperty, 10.5d);
        connection.SetValue(TextBlock.ForegroundProperty, StudioTheme.SuccessBrush);
        connection.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        connection.SetValue(DockPanel.DockProperty, Dock.Right);
        footer.AppendChild(connection);
        var stageBadge = new FrameworkElementFactory(typeof(Border));
        stageBadge.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(38, StudioTheme.AccentColor.R, StudioTheme.AccentColor.G, StudioTheme.AccentColor.B)));
        stageBadge.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        stageBadge.SetValue(Border.PaddingProperty, new Thickness(7, 3, 7, 3));
        stageBadge.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        var stage = new FrameworkElementFactory(typeof(TextBlock));
        stage.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(ProjectRow.Stage)));
        stage.SetValue(TextBlock.FontSizeProperty, 10.5d);
        stage.SetValue(TextBlock.ForegroundProperty, StudioTheme.AccentSoftBrush);
        stageBadge.AppendChild(stage);
        footer.AppendChild(stageBadge);
        details.AppendChild(footer);
        root.AppendChild(details);
        template.VisualTree = root;
        return template;
    }

    private async void OnRootLoaded(object sender, RoutedEventArgs args)
    {
        if (accountInitialized)
            return;
        accountInitialized = true;
        await dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
        // Once at start, never on a clock (owner, 2026-10-26: «цаг тутам бишээ … шинэ хувилбар
        // нийтлэхэд л мэдэгддэг байх хэрэгтэй»).
        _ = CheckForProductUpdateAsync(interactive: false);
        // Then only when the server says a new Studio is published (through Erk-S Sync).
        _ = StudioReleaseListener.RunAsync(
            version => dispatcher.BeginInvoke(new Action(() => OnStudioPublished(version))),
            releaseListening.Token,
            projectId => dispatcher.BeginInvoke(new Action(() => OnProjectChatChanged(projectId))),
            notificationKind => dispatcher.BeginInvoke(new Action(() => _ = RefreshNotificationsAsync())),
            projectId => dispatcher.BeginInvoke(new Action(() => _ = OnProjectAccessChangedAsync(projectId))),
            projectId => dispatcher.BeginInvoke(new Action(() => OnPresenceChanged(projectId))),
            projectId => dispatcher.BeginInvoke(new Action(() => _ = OnNoorogDeliveryArrivedAsync(projectId))),
            () => dispatcher.BeginInvoke(new Action(() => _ = OnSyncDeviceUnknownAsync())));
        bool restored = await account.TryRestoreAsync();
        accountRestoreTried = true;
        UpdateAccountUi();
        if (restored)
        {
            await RefreshProjectsAsync();
            SetStatus("Cloud ERA төслүүд шинэчлэгдлээ.");
        }
        else if (string.IsNullOrWhiteSpace(account.LastError))
        {
            await EnsureSignedInAsync();
        }
        else
        {
            await RefreshProjectsAsync();
            SetStatus("Studio session сэргээж чадсангүй: " + account.LastError + " Нэвтрэх товчоор лицензээ дахин шалгана уу.");
        }

        await EnforceCompanionLicenseAsync();

        // 🔴 THE FIRST MOMENT THE SESSION IS FINAL IS THE FIRST MOMENT THIS CAN BE
        // ASKED. A seated machine is covered by the constructor before anyone is signed
        // in - deliberately, so the shell is never usable behind an unfinished restore -
        // and the owner asked for the PIN only when switching INTO bot state. Asked any
        // earlier this reads an empty session and leaves the lock exactly where it was.
        ReleaseBotLockIfOwnerIsActing();
        InstallBotLockIfBotIsActing();
        actingIdentityKnown.TrySetResult();

        // ⚠ AND THE NAVIGATION, ON THE SILENT PATH TOO. RebuildNavigation was added to
        // the INTERACTIVE sign-in when the owner lost their menu - «компани цэс алга
        // болчихсон» - and the ordinary launch, which restores silently and shows no
        // dialog, was left without it. Harmless only while HiddenFromABot is empty by
        // decision №28; the day an entry is added, the ordinary launch loses the menu
        // again. Idempotent, so an unseated machine pays a rebuild and nothing else.
        RebuildNavigation();

        // 🔴 EVERY WAY OF ARRIVING SIGNED IN ENDS HERE, AND ONLY ONE OF THEM
        // USED TO ASK FOR THE PROOF. The token was fetched inside the
        // interactive sign-in only, so the ordinary launch - where Studio
        // restores its own stored session and never shows a dialog - published
        // an identity with no proof behind it and never went back for one.
        // Three products would then refuse on a machine that was signed in,
        // saying «the proof has not arrived yet» forever.
        //
        // Measured on the installed 0.001.58 build: the record came out Active
        // with no token, and the missing server deployment hid it - a true
        // second cause for the same symptom. Placed after the enforcement loop
        // because that loop can sign somebody in too, so this is the first point
        // where the session is final however it was reached.
        await EnsureSsoHandoffTokenAsync();
    }

    /// <summary>
    /// Studio opens only for an account holding an active Platform or CityGen
    /// licence. The check runs once the account has had its chance to sign in,
    /// and the user may retry, obtain a licence, or close Studio. Enforcement
    /// is off for development builds and loopback servers
    /// (<see cref="StudioCompanionEnforcement"/>), so this is inert until an
    /// official build ships.
    /// </summary>
    private async Task EnforceCompanionLicenseAsync()
    {
        while (true)
        {
            StudioCompanionDecision decision = account.EvaluateCompanionAccess();
            if (decision.AllowsStudio)
                return;

            var dialog = new StudioCompanionRequiredDialog(decision, account.SuggestedServerUrl)
            {
                Owner = Window.GetWindow(Root),
            };
            if (dialog.ShowDialog() != true)
            {
                AppDomain.CurrentDomain.SetData("ErkS.Studio.ExitReason", "companion licence dialog declined");
                Application.Current?.Shutdown();
                return;
            }

            await EnsureSignedInAsync();
            UpdateAccountUi();
        }
    }

    private async Task CheckForProductUpdateAsync(bool interactive)
    {
        if (productUpdateCheckInProgress)
            return;

        if (interactive && availableProductUpdate?.IsUpdateAvailable == true)
        {
            ShowProductUpdateDialog(availableProductUpdate);
            return;
        }

        if (!interactive && StudioDeltaUpdate.TakeFailedApply() is { } failedUpdate)
        {
            SetStatus(failedUpdate);
            StudioMessageDialog.Show(Window.GetWindow(Root), failedUpdate, "Erk-S Studio шинэчлэлт", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        productUpdateCheckInProgress = true;
        productUpdateButton.IsEnabled = false;
        SetProductUpdateButtonLabel("Шалгаж байна");
        RefreshProductUpdateIndicator();
        try
        {
            StudioUpdateLatestResponse result = await productUpdates.CheckAsync();
            availableProductUpdate = result.IsUpdateAvailable ? result : null;
            if (result.IsUpdateAvailable)
            {
                SetProductUpdateButtonLabel(string.IsNullOrWhiteSpace(result.Version) ? "Шинэ хувилбар" : result.Version);
                productUpdateButton.ToolTip = $"Erk-S Studio {result.Version} татаж суулгах";
                SetStatus($"Erk-S Studio {result.Version} шинэ хувилбар бэлэн байна.");
                if (interactive)
                    ShowProductUpdateDialog(result);
                else
                    _ = PrepareProductUpdateAsync(result);
                return;
            }

            SetProductUpdateButtonLabel("Шинэчлэлт");
            productUpdateButton.ToolTip = "Erk-S Studio шинэчлэлт шалгах";
            if (interactive)
            {
                StudioMessageDialog.Show(
                    Window.GetWindow(Root),
                    $"Erk-S Studio {StudioReleaseInfo.ShortVersion} хамгийн сүүлийн хувилбар байна.",
                    "Шинэчлэлт",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException)
        {
            SetProductUpdateButtonLabel("Шинэчлэлт");
            productUpdateButton.ToolTip = "Шинэчлэлт шалгах үед алдаа гарлаа. Дахин оролдох";
            if (interactive)
            {
                StudioMessageDialog.Show(
                    Window.GetWindow(Root),
                    "Шинэчлэлт шалгаж чадсангүй. Интернет холболтоо шалгаад дахин оролдоно уу.\n\n" + exception.Message,
                    "Erk-S Studio шинэчлэлт",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
        finally
        {
            productUpdateCheckInProgress = false;
            productUpdateButton.IsEnabled = true;
            RefreshProductUpdateIndicator();
        }
    }

    /// <summary>
    /// A new version is fetched in the background as soon as it is known (owner, 2026-10-26: files that are
    /// not loaded are replaced without closing; closing is asked only for loaded ones; Master, 2026-10-27:
    /// the laptop knew 127 and waited). Only changed files come: «live» ones go in now; the rest wait for
    /// Studio's own close - nothing is closed for the person, nothing is saved for them.
    /// </summary>
    private async Task PrepareProductUpdateAsync(StudioUpdateLatestResponse update)
    {
        if (string.IsNullOrWhiteSpace(update.Version) || preparingUpdateVersion == update.Version)
            return;
        preparingUpdateVersion = update.Version;
        try
        {
            StudioDeltaResult delta = await productUpdates.TryDeltaAsync(update);
            switch (delta.Outcome)
            {
                case StudioDeltaOutcome.AppliedLive:
                    availableProductUpdate = null;
                    SetProductUpdateButtonLabel("Шинэчлэлт");
                    productUpdateButton.ToolTip = "Erk-S Studio шинэчлэлт шалгах";
                    SetStatus($"Erk-S Studio {update.Version} шинэчлэлт Studio-г хаалгүйгээр орлоо.");
                    RefreshProductUpdateIndicator();
                    break;
                case StudioDeltaOutcome.ReadyToRestart:
                    preparedUpdateStaging = delta.Staging;
                    productUpdateButton.ToolTip = $"Erk-S Studio {update.Version} татагдсан — Studio-г хаахад сууна (одоо суулгах бол дарна уу)";
                    SetStatus($"Erk-S Studio {update.Version} татагдлаа — Studio-г хаахад сууна.");
                    break;
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or InvalidOperationException or TaskCanceledException or UnauthorizedAccessException)
        {
            preparingUpdateVersion = ""; // the next notice tries again; the button still offers it
        }
    }

    /// <summary>Studio closes by the person's own hand: a fetched update goes in behind it, Studio is not started again.</summary>
    private void ApplyPreparedUpdateOnClose()
    {
        if (preparedUpdateStaging is not { } staging || StudioDeltaUpdate.ApplierLaunched)
            return;
        try
        {
            StudioDeltaUpdate.LaunchApplier(staging, relaunchStudio: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // The button offers it again at the next start.
        }
    }

    /// <summary>A Studio version was published: one check now, so the button shows «Шинэчлэлт бэлэн» at once.</summary>
    private void OnStudioPublished(string version)
    {
        static string Plain(string? text) => (text ?? "").Trim().TrimStart('v', 'V');
        string published = Plain(version);
        if (published.Length == 0 ||
            published.Equals(Plain(StudioDeltaUpdate.InstalledVersion ?? StudioReleaseInfo.ShortVersion), StringComparison.OrdinalIgnoreCase) ||
            published.Equals(Plain(availableProductUpdate?.Version), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        _ = CheckForProductUpdateAsync(interactive: false);
    }

    private void ShowProductUpdateDialog(StudioUpdateLatestResponse update)
    {
        var dialog = new StudioUpdateDialog(productUpdates, update)
        {
            Owner = StudioDialogFront.Owner(Window.GetWindow(Root)),
        };
        StudioDialogFront.Keep(dialog);
        dialog.ShowDialog();
    }

    private void SetProductUpdateButtonLabel(string label)
    {
        if (productUpdateButton.Content is StackPanel stack &&
            stack.Children.Count > 1 &&
            stack.Children[1] is TextBlock text)
        {
            text.Text = label;
        }
    }

    private void RefreshProjects()
    {
        if (string.IsNullOrWhiteSpace(loadedProfileImageKey))
        {
            requestedProfileImageKey = "";
            UpdateAccountUi();
        }
        _ = RefreshProjectsAsync();
    }

    private async Task RefreshProjectsAsync(bool refreshNotifications = true)
    {
        StudioOperationContext operationContext = CaptureOperationContext();
        if (!account.IsSignedIn)
        {
            if (refreshNotifications)
                await RefreshNotificationsAsync();
            if (!IsOperationContextCurrent(operationContext))
                return;
            projectRows = Array.Empty<ProjectRow>();
            RefreshHomeRecentProjects();
            projectRefreshNotice = "";
            ApplyProjectFilter();
            return;
        }

        if (refreshNotifications)
            await RefreshNotificationsAsync();
        if (!IsOperationContextCurrent(operationContext))
            return;
        RefreshLocalProjectCompanySnapshotsFromCache();
        // A seated machine sees only what its seat is assigned. An unread
        // assignment list hides everything rather than nothing - see
        // StudioBotProjectVisibility.
        List<ProjectCatalogItem> localProjects = new LocalProjectCatalog()
            .ListProjects()
            .Where(item => MaySeeProject(item.ProjectId))
            .ToList();
        var rows = new List<ProjectRow>();
        string cloudError = "";
        try
        {
            // Filtered by the seat exactly as the local catalogue above is.
            // Leaving the server's answer unfiltered was how an unassigned
            // project stayed on screen with a working way in - and a client
            // that shows a row the server would refuse is a client that
            // depends on the server having been deployed.
            IReadOnlyList<StudioCloudProjectSummary> cloudProjects =
                (await account.ListProjectsAsync())
                    .Where(item => MaySeeProject(item.ProjectId))
                    .ToList();
            if (!IsOperationContextCurrent(operationContext))
                return;
            var accessibleProjectIds = cloudProjects
                .Select(item => item.ProjectId)
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var matchedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (StudioCloudProjectSummary cloud in cloudProjects)
            {
                ProjectCatalogItem? local = localProjects.FirstOrDefault(item =>
                    !string.IsNullOrWhiteSpace(cloud.ProjectId) &&
                    item.ProjectId.Equals(cloud.ProjectId, StringComparison.OrdinalIgnoreCase));
                if (local is not null)
                    matchedPaths.Add(local.ProjectPath);
                string initiatorType = string.IsNullOrWhiteSpace(cloud.PlanningAuthorityName)
                    ? ProjectInitiatorTypes.DesignOrganization
                    : ProjectInitiatorTypes.GovernmentAuthority;
                string initiatorOrganization = string.IsNullOrWhiteSpace(cloud.PlanningAuthorityName)
                    ? cloud.DesignOrganizationName
                    : cloud.PlanningAuthorityName;
                string designOrganization = local is not null && !string.IsNullOrWhiteSpace(local.DesignOrganization)
                    ? local.DesignOrganization
                    : cloud.DesignOrganizationName;
                rows.Add(new ProjectRow(
                    cloud.ProjectCode,
                    cloud.Name,
                    ProjectStageLabel(cloud.CurrentStage),
                    ProjectCreatorLabel(initiatorType, initiatorOrganization),
                    designOrganization,
                    local is null ? "Cloud · Mirror үүсээгүй" : "Cloud · Linked",
                    local?.ProjectPath ?? "",
                    local?.IsLegacyProject ?? false,
                    cloud.ProjectId,
                    local is null,
                    cloud.CurrentUserIsCreator,
                    cloud.CurrentUserScopes)
                {
                    UpdatedAtUtc = cloud.UpdatedAtUtc,
                });
            }

            rows.AddRange(localProjects
                .Where(item =>
                    !matchedPaths.Contains(item.ProjectPath) &&
                    !item.Origin.Equals(ProjectOrigins.Cloud, StringComparison.OrdinalIgnoreCase))
                .Select(ToProjectRow));

            if (state.HasOpenProject &&
                state.Project.Cloud.Origin.Equals(ProjectOrigins.Cloud, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(state.Project.Cloud.ServerProjectId) &&
                !accessibleProjectIds.Contains(state.Project.Cloud.ServerProjectId))
            {
                // A seat is shut out for a different reason than a person, and
                // saying "your membership ended" to a machine whose assignment
                // list simply has not been read would be a false report.
                //
                // 🔴 THE SENTENCE WAS ALREADY RIGHT AND THE ACTION WAS STILL
                // WRONG. Somebody thought about the unread-assignments case and
                // fixed what the person is TOLD - «Ботын томилолт уншигдаагүй
                // тул төслүүд харагдахгүй» - while the branch went on closing
                // the open project underneath it. An unread list is the absence
                // of an answer, not an answer, and it must not cost a workspace.
                if (ActingAsBot && botAssignedProjectIds is null)
                {
                    SetStatus(
                        StudioBotProjectVisibility.ExplainRefusal(botAssignedProjectIds) +
                        " Төсөл нээлттэй хэвээр байна.");
                }
                else
                {
                    CloseCurrentCloudProjectAfterAccessEnded(
                        ActingAsBot
                            ? StudioBotProjectVisibility.ExplainRefusal(botAssignedProjectIds) +
                              " Локал эх файл болон mirror устгагдаагүй."
                            : "Төслийн гишүүний эрх дууссан тул Cloud төсөл таны жагсаалтаас хасагдлаа. Локал эх файл болон mirror устгагдаагүй.");
                    // The close above is the intended workspace transition for
                    // this exact account response. Continue applying the already
                    // verified project list against the new no-project context.
                    operationContext = CaptureOperationContext();
                }
            }
        }
        catch (Exception exception) when (exception is StudioAccountException or HttpRequestException or TaskCanceledException)
        {
            if (!IsOperationContextCurrent(operationContext))
                return;
            cloudError = exception.Message;

            // 🔴 THIS BRANCH WIDENS WHAT IS SHOWN, AND SAYS SO. Everywhere else a
            // cloud-origin folder appears only because the SERVER returned that
            // project for this account; here every project on the disk is listed,
            // because being able to work offline is the point. The behaviour is not
            // being changed - the silent part is.
            //
            // ⚠ AND THE REASON IT MATTERS IS THE OWNER'S OWN WARNING (Decision 29):
            // «локал төслүүд өөр өөр эзэмшигчийн хаяг дээр харагдаад байх вий». The
            // project folder is per WINDOWS user, not per account, and a plain local
            // project carries no owner field at all - so on a machine two accounts
            // share, this list is the one place they meet. Naming it is what a reader
            // needs until that gap is closed by a decision.
            rows.AddRange(localProjects.Select(ToProjectRow));
            SetStatus(
                "Cloud ERA төслийн жагсаалт шинэчлэгдсэнгүй: " + cloudError +
                " Сервертэй холбогдох хүртэл зөвхөн энэ компьютер дээрх төслүүд " +
                "харагдана — тэдгээрийн дунд өөр бүртгэлийн төсөл байж болно.");
        }

        if (!IsOperationContextCurrent(operationContext))
            return;
        rows = rows
            .OrderByDescending(item => item.IsCloudOnly)
            .ThenBy(item => item.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();
        projectRows = rows;
        projectRefreshNotice = string.IsNullOrWhiteSpace(cloudError) ? "" : "Cloud түр холбогдсонгүй";
        projectsSummaryText.ToolTip = LocalProjectCatalog.DefaultRoot;
        ApplyProjectFilter();
        UpdateSelectedProjectLifecycleAction();
        RefreshHomeRecentProjects();
        StartProjectThumbnailLoading(rows);
    }

    private void ApplyProjectFilter()
    {
        string query = projectSearchBox.Text.Trim();
        IReadOnlyList<ProjectRow> visibleRows = string.IsNullOrWhiteSpace(query)
            ? projectRows
            : projectRows.Where(item =>
                    item.Code.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                    item.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                    item.Stage.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                    item.Company.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                    item.Creator.Contains(query, StringComparison.CurrentCultureIgnoreCase))
                .ToList();
        // An organization the search has emptied is no longer a place to stand.
        if (projectBrowserOrganization.Length > 0 &&
            !visibleRows.Any(row => row.CompanyLabel.Equals(
                projectBrowserOrganization,
                StringComparison.CurrentCultureIgnoreCase)))
        {
            projectBrowserOrganization = "";
        }
        ApplyProjectBrowserView(BuildProjectBrowserItems(visibleRows));
        _ = EnsurePartnerOrganizationLogosAsync(visibleRows);

        if (ActingAsBot)
        {
            // 🔴 ASKED BEFORE «not signed in», BECAUSE A SEAT IS NOT SIGNED IN AND
            // IS NOT WAITING TO BE. It came in through its PIN, and «Cloud ERA
            // бүртгэлээр нэвтэрнэ үү» is advice that changes nothing if followed -
            // or that talks somebody out of bot state to fix a list that is empty
            // for an entirely different reason. The owner said what it should say:
            // «Тухайн суудалд томилогдсон төсөл одоогоор байхгүй».
            (string title, string message) =
                StudioBotProjectVisibility.ExplainEmptyList(botAssignedProjectIds);
            projectsSummaryText.Text = "0 төсөл";
            projectsEmptyTitle.Text = title;
            projectsEmptyMessage.Text = message;
        }
        else if (!account.IsSignedIn)
        {
            projectsSummaryText.Text = "Нэвтрээгүй";
            projectsEmptyTitle.Text = "Cloud ERA бүртгэлээр нэвтэрнэ үү";
            projectsEmptyMessage.Text = "Лицензтэй бүртгэлээр нэвтэрсний дараа cloud болон локал төслүүд энд харагдана.";
        }
        else if (projectRows.Count == 0)
        {
            projectsSummaryText.Text = "0 төсөл";
            projectsEmptyTitle.Text = "Төсөл одоогоор алга";
            projectsEmptyMessage.Text = "Шинэ төсөл үүсгэх эсвэл өмнөх төслийн файлыг нээнэ үү.";
        }
        else if (visibleRows.Count == 0)
        {
            projectsSummaryText.Text = $"0/{projectRows.Count} төсөл";
            projectsEmptyTitle.Text = "Хайлтад тохирох төсөл олдсонгүй";
            projectsEmptyMessage.Text = "Код, төслийн нэр, үе шат эсвэл байгууллагын нэрээр дахин хайна уу.";
        }
        else
        {
            projectsSummaryText.Text = string.IsNullOrWhiteSpace(query)
                ? $"{projectRows.Count} төсөл"
                : $"{visibleRows.Count}/{projectRows.Count} төсөл";
            if (!string.IsNullOrWhiteSpace(projectRefreshNotice))
                projectsSummaryText.Text += " · " + projectRefreshNotice;
        }
        projectsEmptyState.Visibility = visibleRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void StartProjectThumbnailLoading(IReadOnlyList<ProjectRow> rows)
    {
        projectThumbnailLoadCancellation?.Cancel();
        projectThumbnailLoadCancellation?.Dispose();
        projectThumbnailLoadCancellation = null;
        if (rows.All(item => string.IsNullOrWhiteSpace(item.Path)))
            return;

        var cancellation = new CancellationTokenSource();
        projectThumbnailLoadCancellation = cancellation;
        _ = LoadProjectThumbnailsAsync(rows, cancellation.Token);
    }

    private async Task LoadProjectThumbnailsAsync(IReadOnlyList<ProjectRow> rows, CancellationToken cancellationToken)
    {
        foreach (ProjectRow row in rows)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                string? pdfPath = FindProjectPreviewPdf(row);
                if (pdfPath is null)
                    continue;
                BitmapSource? thumbnail = await projectThumbnailImages.GetPageAsync(
                    pdfPath,
                    pageNumber: 1,
                    pixelWidth: 640,
                    cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                row.SetThumbnail(thumbnail);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // The card keeps its branded placeholder when no readable album preview is available.
            }
        }
    }

    private static string? FindProjectPreviewPdf(ProjectRow row)
    {
        if (string.IsNullOrWhiteSpace(row.Path))
            return null;
        string? projectFolder = Path.GetDirectoryName(row.Path);
        if (string.IsNullOrWhiteSpace(projectFolder))
            return null;
        string albumsFolder = Path.Combine(projectFolder, ProjectWorkspace.DefaultOutputRelativePath);
        if (!Directory.Exists(albumsFolder))
            return null;
        return Directory.EnumerateFiles(albumsFolder, "*.pdf", SearchOption.AllDirectories)
            .Select(path => new FileInfo(path))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Select(file => file.FullName)
            .FirstOrDefault();
    }

    private async Task CreateProjectAsync()
    {
        if (!EnsureWorkspaceLifecycleChangeAllowed())
            return;
        projectOpenInProgress = true;
        try
        {
            await CreateProjectCoreAsync();
        }
        finally
        {
            projectOpenInProgress = false;
        }
    }

    private async Task CreateProjectCoreAsync()
    {
        if (!await EnsureSignedInAsync())
            return;
        long accountEpoch = account.SessionEpoch;

        IReadOnlyList<StudioCloudOrganization> organizations;
        try
        {
            SetStatus("Бүртгэлд хамаарах байгууллагуудыг уншиж байна...");
            organizations = await account.ListOrganizationsAsync();
            if (account.SessionEpoch != accountEpoch)
                return;
        }
        catch (Exception exception) when (exception is StudioAccountException or HttpRequestException or TaskCanceledException)
        {
            SetStatus("Байгууллагын бүртгэл уншигдсангүй: " + exception.Message);
            return;
        }

        bool hasManagedDesignOrganization = organizations.Any(
            StudioOrganizationAccessPolicy.CanCreateDesignProject);
        if (!hasManagedDesignOrganization)
        {
            SelectPage(StudioPage.Companies);
            SetStatus("Төсөл үүсгэхийн өмнө Компани хэсэгт админ эрхтэй зураг төслийн байгууллага үүсгэнэ үү.");
            return;
        }

        var dialog = new NewProjectDialog(
            organizations,
            organization => LoadLogoImage(companyEntries
                .Select(entry => entry.Profile)
                .FirstOrDefault(profile => profile.OrganizationId.Equals(
                    organization.OrganizationId,
                    StringComparison.OrdinalIgnoreCase))
                ?.LogoPath))
        {
            Owner = Window.GetWindow(Root),
        };
        if (dialog.ShowDialog() != true)
            return;
        StudioCloudOrganization? chosen = dialog.SelectedOrganization;
        if (chosen is null)
        {
            SetStatus("Төсөл үүсгэхэд алдаа: Төсөл үүсгэх байгууллага сонгогдоогүй байна.");
            return;
        }
        await CreateProjectForOrganizationAsync(
            dialog.CreationRequest,
            chosen,
            accountEpoch,
            counterparty => StudioRelationshipBoundary.Confirm(
                Window.GetWindow(Root),
                StudioRelationshipAction.CreateProjectForClient,
                counterparty));
    }

    /// <summary>
    /// «Шинэ төсөл» after its dialog: the project on Cloud ERA and its local mirror. The button and the bridge's
    /// «create-project» both come here; only the relationship confirmation differs (the dialog, or confirm=true).
    /// Returns the created project's code, or null - the status line says why.
    /// </summary>
    private async Task<string?> CreateProjectForOrganizationAsync(
        ProjectCreationRequest chosenRequest,
        StudioCloudOrganization selectedOrganization,
        long accountEpoch,
        Func<string, bool> confirmRelationship)
    {
        try
        {
            ProjectCreationRequest request = AttachAccountIdentity(chosenRequest);
            string relationshipCounterparty = string.IsNullOrWhiteSpace(request.ClientName)
                ? selectedOrganization.LegalName
                : request.ClientName;
            if (!confirmRelationship(relationshipCounterparty))
                return null;
            string localPath = Path.Combine(
                ProjectWorkspacePaths.DefaultRoot,
                SafePathSegment(request.Code),
                ProjectWorkspace.DefaultFileName);
            if (File.Exists(localPath))
                throw new InvalidOperationException($"Ижил кодтой локал төсөл байна: {localPath}");

            SetStatus("Cloud ERA дээр төсөл үүсгэж байна...");
            var cloudRequest = new StudioCloudProjectCreateRequest
            {
                ProjectCode = request.Code,
                Name = request.Name,
                Location = request.SiteAddress,
                Description = request.Description,
                TemplateId = StudioProjectCreationClassification.ResolveTemplateId(
                    request.ProjectType,
                    request.InitialStageType),
                ProjectType = request.ProjectType,
                InitialStageType = request.InitialStageType,
                ClientName = request.ClientName,
                ClientEmail = request.ClientEmail,
                InitiatorType = request.InitiatorType,
                InitiatorOrganizationId = request.InitiatorOrganizationId,
                InitiatorOrganizationName = request.InitiatorOrganizationName,
            };
            StudioCloudProjectDetail cloud = await account.CreateProjectAsync(cloudRequest);
            if (account.SessionEpoch != accountEpoch ||
                account.Current is null)
            {
                SetStatus(
                    "Төсөл сервер дээр үүссэн боловч бүртгэл солигдсон тул локал mirror үүсгээгүй. Төслийн жагсаалтаа шинэчилнэ үү. [reason: project_create_account_context_changed]");
                return null;
            }
            state.NewProject(request);
            state.LinkCurrentProjectToCloud(
                cloud,
                account.Current!.ServerUrl,
                account.Current.Email,
                request);
            await ApplyCloudProjectRenderProfileAsync(cloud);
            if (request.InitiatorType.Equals(ProjectInitiatorTypes.DesignOrganization, StringComparison.OrdinalIgnoreCase))
                ApplyCompanyToOpenProject(MapCloudCompany(selectedOrganization), rebuildAlbum: false);
            EnterProjectWorkspace(StudioPage.Foundation);
            SetStatus($"Cloud ERA төсөл болон локал mirror үүслээ: {state.ProjectPath}");
            return request.Code;
        }
        catch (Exception exception)
        {
            SetStatus($"Төсөл үүсгэхэд алдаа: {exception.Message}");
            return null;
        }
    }

    private async Task OpenProjectFromFileAsync()
    {
        if (!EnsureWorkspaceLifecycleChangeAllowed())
            return;
        var dialog = new OpenFileDialog
        {
            Filter = $"Erk-S Studio төсөл (*{ProjectWorkspace.FileExtension};*{AlbumProject.FileExtension})|*{ProjectWorkspace.FileExtension};*{AlbumProject.FileExtension}",
        };
        if (dialog.ShowDialog() == true)
        {
            await OpenProjectAsync(dialog.FileName);
        }
    }

    private async Task OpenSelectedProjectAsync()
    {
        if (projectsList.SelectedItem is not ProjectRow row)
        {
            if (!EnsureWorkspaceLifecycleChangeAllowed())
                return;
            SetStatus("Нээх төслөө сонгоно уу.");
            return;
        }

        await OpenProjectRowAsync(row);
    }

    /// <summary>
    /// Opens one project. Named rather than read off the list's selection,
    /// because the home page offers projects while the list itself is showing
    /// organization folders - selecting a row that is not in the list does
    /// nothing, so routing through the selection opened nothing at all.
    /// </summary>
    private async Task OpenProjectRowAsync(ProjectRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!EnsureWorkspaceLifecycleChangeAllowed())
            return;
        if (!await EnsureSignedInAsync())
            return;

        if (!SeatMayOpen(row.ServerProjectId, row.Path))
            return;

        if (row.IsCloudOnly)
        {
            await OpenCloudProjectAsync(row);
            return;
        }
        await OpenProjectAsync(row.Path);
    }

    /// <summary>
    /// Asks which folder to open when more than one on this disk claims the
    /// same project. Returns an empty string when the person cancels.
    ///
    /// It only ever OPENS one. Merging two folders, or deleting either, is the
    /// user's decision to make with their own files in front of them - not
    /// something to do on their behalf inside an open.
    /// </summary>
    private async Task<string> ChooseProjectHomeAsync(string code, ProjectFolderPlan plan)
    {
        await Task.CompletedTask;
        string preferred = ProjectWorkspacePaths.GetProjectFolder(plan.ProjectPath);
        string others = string.Join(
            Environment.NewLine,
            plan.RivalPaths.Select(path => "  • " + ProjectWorkspacePaths.GetProjectFolder(path)));

        MessageBoxResult answer = StudioMessageDialog.Show(
            Window.GetWindow(Root),
            $"«{code}» төсөл энэ компьютер дээр нэгээс олон хавтастай байна." + Environment.NewLine + Environment.NewLine +
            "Ажлын файлууд агуулсан нь:" + Environment.NewLine +
            "  • " + preferred + Environment.NewLine + Environment.NewLine +
            "Мөн ижил төсөл гэж бичигдсэн:" + Environment.NewLine + others + Environment.NewLine + Environment.NewLine +
            "Эхнийхийг нээх үү? (Үгүй гэвэл юу ч нээхгүй. Хавтас нэгтгэх, устгах ажиллагаа хийгдэхгүй.)",
            "Төслийн хавтас",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes)
        {
            SetStatus($"«{code}» төслийг нээгээгүй. Хавтаснуудыг өөрөө шалгаад дахин оролдоно уу.");
            return "";
        }
        return plan.ProjectPath;
    }

    private async Task OpenCloudProjectAsync(ProjectRow row)
    {
        if (!EnsureWorkspaceLifecycleChangeAllowed())
            return;
        // Asked here too, not only by the caller. This is where a project that
        // was never assigned to the seat actually opened.
        if (!SeatMayOpen(row.ServerProjectId, row.Path))
            return;
        projectOpenInProgress = true;
        long accountEpoch = account.SessionEpoch;
        try
        {
            suppressAutomaticAlbumRebuild = true;
            SetStatus($"{row.Code} локал mirror үүсгэж байна...");
            StudioCloudProjectDetail cloud = await account.GetProjectAsync(row.ServerProjectId);
            if (account.SessionEpoch != accountEpoch ||
                account.Current is null)
            {
                SetStatus(
                    "Cloud төсөл уншигдах үед бүртгэл солигдсон тул локал mirror үүсгээгүй. [reason: project_open_account_context_changed]");
                return;
            }
            string folderCode = cloud.Project.ProjectCode;
            string forkedCode = folderCode + "-" +
                cloud.Project.ProjectId[..Math.Min(8, cloud.Project.ProjectId.Length)];
            // Where this project lives is decided by ProjectFolderPlanner, on
            // the project's identity. Deciding it here, by whether a folder of
            // that NAME existed, is what gave six projects an empty twin and
            // then hid the folder holding every source behind it.
            ProjectFolderPlan plan = ProjectFolderPlanner.Plan(
                cloud.Project.ProjectId,
                Path.Combine(
                    ProjectWorkspacePaths.DefaultRoot,
                    SafePathSegment(folderCode),
                    ProjectWorkspace.DefaultFileName),
                Path.Combine(
                    ProjectWorkspacePaths.DefaultRoot,
                    SafePathSegment(forkedCode),
                    ProjectWorkspace.DefaultFileName),
                new LocalProjectCatalog().ListProjectFolders());

            if (plan.Decision == ProjectFolderDecision.OpenExistingHome)
            {
                // It already lives here. Opening the local workspace is the
                // whole point - creating another one beside it is what lost the
                // user their sources. Nothing is moved, merged or deleted; a
                // second folder claiming the same project is offered, not acted
                // on.
                string home = plan.RivalPaths.Count == 0
                    ? plan.ProjectPath
                    : await ChooseProjectHomeAsync(row.Code, plan);
                if (home.Length == 0)
                    return;

                await OpenProjectAsync(home);
                return;
            }

            if (plan.Decision == ProjectFolderDecision.CreateBesideDifferentProject)
                folderCode = forkedCode;
            string clientEmail = cloud.Participants
                .FirstOrDefault(item => item.Roles.Contains("Client", StringComparer.OrdinalIgnoreCase))?.AccountEmail ?? "";
            string initiatorType = string.IsNullOrWhiteSpace(cloud.Project.PlanningAuthorityName)
                ? ProjectInitiatorTypes.DesignOrganization
                : ProjectInitiatorTypes.GovernmentAuthority;
            string initiatorOrganization = string.IsNullOrWhiteSpace(cloud.Project.PlanningAuthorityName)
                ? cloud.Project.DesignOrganizationName
                : cloud.Project.PlanningAuthorityName;
            state.NewProject(new ProjectCreationRequest
            {
                Code = folderCode,
                Name = cloud.Project.Name,
                Description = cloud.ProjectInformation.BuildingPurpose,
                Channel = ProjectCreationChannels.Server,
                InitiatorType = initiatorType,
                InitiatorOrganizationName = initiatorOrganization,
                InitiatorUserId = account.Current!.Email,
                InitiatorDisplayName = AccountActorName(account.Current),
                ClientName = cloud.Project.ClientName,
                ClientEmail = clientEmail,
                SiteAddress = cloud.ProjectInformation.Location,
                ProjectType = StudioProjectCreationClassification.ResolveCloudProjectType(cloud),
                InitialStageType = StudioProjectCreationClassification.ResolveCloudStageType(cloud),
                InitialStageName = StudioProjectCreationClassification.ResolveStageName(
                    StudioProjectCreationClassification.ResolveCloudProjectType(cloud),
                    StudioProjectCreationClassification.ResolveCloudStageType(cloud)),
            });
            state.LinkCurrentProjectToCloud(
                cloud,
                account.Current!.ServerUrl,
                account.Current.Email);
            await ApplyCloudProjectRenderProfileAsync(cloud);
            EnterProjectWorkspace();
            await DrainSuppressedAlbumRebuildEventsAsync();
            CloudAlbumCacheRefreshResult albumRefresh = await RefreshCloudAlbumPreviewAsync(
                cloud.Project.ProjectId,
                cloud.Albums);
            bool albumCached = albumRefresh.HasCurrentAlbum;
            await DrainSuppressedAlbumRebuildEventsAsync();
            ProjectCloudSyncMetadata.MarkCloudRefreshed(
                state.Project,
                cloud.Project.ConcurrencyToken,
                DateTimeOffset.UtcNow);
            state.SaveProject();
            BindProjectToUi();
            SetStatus(state.Project.Cloud.CanonicalAlbumRebuildPending
                ? albumCached
                    ? "Cloud ERA төслийн локал mirror нээгдлээ. Canonical rebuild pending боловч " +
                      "хамгийн сүүлийн баталгаатай PDF харагдаж байна; source эзэмшигч Studio " +
                      $"үлдсэн бүрдлийг sync хийнэ. [reason: {StudioCanonicalAlbumRebuildPolicy.DiagnosticReasonCode}] " +
                      state.ProjectPath
                    : "Cloud ERA төслийн локал mirror нээгдлээ. Canonical rebuild pending бөгөөд " +
                      "баталгаатай PDF одоогоор алга; source эзэмшигч Studio үлдсэн бүрдлийг sync хийнэ. " +
                      $"[reason: {StudioCanonicalAlbumRebuildPolicy.DiagnosticReasonCode}] " +
                      state.ProjectPath
                : albumCached
                    ? $"Cloud ERA төслийн локал mirror болон current album PDF нээгдлээ: {state.ProjectPath}"
                    : $"Cloud ERA төслийн локал mirror нээгдлээ; current album PDF одоогоор алга: {state.ProjectPath}");
        }
        catch (Exception exception)
        {
            SetStatus("Cloud ERA төсөл нээхэд алдаа: " + exception.Message);
        }
        finally
        {
            suppressAutomaticAlbumRebuild = false;
            projectOpenInProgress = false;
        }
    }

    private async Task DrainSuppressedAlbumRebuildEventsAsync()
    {
        await dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ContextIdle);
    }

    private async Task<bool> EnsureSignedInAsync()
    {
        if (account.IsSignedIn)
            return true;
        var dialog = new StudioLoginDialog(account) { Owner = Window.GetWindow(Root) };
        if (dialog.ShowDialog() != true)
        {
            UpdateAccountUi();
            await RefreshProjectsAsync();
            SetStatus("Төсөл нээхийн тулд Erk-S Studio лицензтэй бүртгэлээр нэвтэрнэ үү.");
            return false;
        }
        UpdateAccountUi();

        // 🔴 REBUILT ON THE WAY IN, NOT ONLY ON THE WAY OUT. Signing out has
        // rebuilt the navigation all along; signing in never did. On a machine that
        // holds a bot seat the shell is BUILT with no owner session - so «Компани»
        // and «Төслийн мэдээлэл» were left out at start-up, correctly for a bot, and
        // nothing put them back when the owner arrived. The owner lost a menu they
        // could not get back without unseating the machine.
        RebuildNavigation();
        _ = await EnsureDeviceKeyRegisteredAsync();
        // A seat this machine left while the server was unreachable is still
        // occupied there. An owner session is the credential that releases it,
        // and this is the moment one arrives.
        //
        // Its outcome is CARRIED to the end rather than said here. Announced on
        // the spot it was overwritten by the sign-in message four lines down -
        // so a seat this machine could not release was invisible on the one
        // screen whose credential could have released it.
        BotSeatFlushOutcome flushed = await FlushPendingBotSeatReleasesAsync();
        await EnsureSsoHandoffTokenAsync();
        await RefreshProjectsAsync();
        SetStatus(flushed.After("Cloud ERA бүртгэлээр нэвтэрлээ."));
        return true;
    }

    /// <summary>
    /// Fetches the proof the other products present on this device's behalf.
    ///
    /// Runs right after a sign-in, deliberately: that is where a window and a
    /// person are, so a failure can be shown and acted on. Inside a plugin there
    /// is no such place, and with SSO there is no plugin sign-in left to fall
    /// back to - a failure there would stop four products with no button to
    /// press.
    ///
    /// A failure here is not fatal to Studio and must not read as if it were.
    /// The identity is published either way; what is missing is the proof, and
    /// the plugins say exactly that by name.
    /// </summary>
    /// <summary>
    /// The seat the products' identity is published for: the machine's seat only while the BOT
    /// is the one acting. 🔴 2026-10-24: with the owner signed in on their own seated machine the
    /// record named the locked seat, so every plugin saw a locked seat instead of the owner and
    /// Studio said «Суудлын эрхийн баталгаа хараахан ирээгүй» - «Би үндсэн эрхээрээ нэвтэрсэн бол
    /// тэр … ботын суудал яах гээд саад болоод байгаа юм бэ».
    /// </summary>
    private (string? BotId, string? OrganizationId) SsoSeat(StudioBotDeviceState? seat) =>
        seat is not null && ActingAsBot ? (seat.BotId, seat.OrganizationId) : (null, null);

    private async Task EnsureSsoHandoffTokenAsync()
    {
        StudioBotDeviceState? seat = StudioBotDeviceStateStore.Read();

        // Nothing to mint against: no session and no open seat. The record
        // already names that state, and adding a licence sentence here would put
        // it in front of somebody who simply has not signed in yet.
        //
        // Cheap to call more than once: the account service returns immediately
        // when the published record already carries a token, so the sign-in path
        // may keep its own call without either becoming conditional on the other.
        if (!account.IsSignedIn && !(seat is not null && unlockedSeatIdentity is not null))
            return;

        try
        {
            (string? ssoBotId, string? ssoOrganizationId) = SsoSeat(seat);
            bool carried = await account.EnsureSsoHandoffTokenAsync(
                ssoBotId,
                ssoOrganizationId,
                unlockedSeatIdentity is not null);
            if (!carried)
            {
                // A seated machine has its own sentence now that it has its own
                // issue route. Telling somebody at a seat to sign in points away
                // from the fix - they usually already are.
                SetStatus(
                    "Нэвтэрлээ. " +
                    StudioSsoRefusalCatalogue.MessageMn(ssoBotId is null
                        ? "sso_handoff_token_missing"
                        : "sso_seat_token_absent"));
            }
        }
        catch (Exception exception)
        {
            SetStatus(
                "Лицензийн баталгаа авахад алдаа: " + exception.Message +
                " — Studio ажиллана, плагинууд хараахан таньж чадахгүй.");
        }
        finally
        {
            ScheduleSsoHandoffRenewal();
        }
    }

    /// <summary>
    /// Fills the account menu with what is true NOW.
    ///
    /// The entries used to be added once, while the shell was being built. On a
    /// seated machine that froze the menu in the state the app launched in, so
    /// the owner could sign in, gain every right the menu is gated on, and
    /// still be looking at the entries of a machine that had none.
    /// </summary>
    /// <summary>
    /// The profile rows: who this machine can act as, and what each will ask for.
    ///
    /// 🔴 A NEW ENTRY POINT ONTO OPERATIONS THAT ALREADY EXIST. Switching in both
    /// directions was already built - entering bot state asks the PIN through the
    /// lock screen, returning asks the whole passport. What was missing was a
    /// place to say WHO, instead of three buttons saying what to do to the device.
    ///
    /// The row you already are does nothing when pressed. Ending a session and
    /// rebuilding it because somebody touched their own name is how a person loses
    /// their place.
    /// </summary>
    private IEnumerable<MenuItem> BuildProfileChoiceItems()
    {
        StudioBotDeviceState? seat = StudioBotDeviceStateStore.Read();
        StudioRememberedProfile? remembered = StudioRememberedProfiles.Read();
        string ownerName = account.Current is { } session
            ? AccountDisplayName(session)
            : remembered?.DisplayName ?? "";

        foreach (StudioProfileChoice choice in StudioProfileChoices.For(
            ownerName,
            seat?.DisplayName,
            actingAsBot: ActingAsBot))
        {
            var item = new MenuItem
            {
                Header = choice.Kind.Length == 0
                    ? choice.Name
                    : choice.Name + "  ·  " + choice.Kind,
                IsChecked = choice.IsCurrent,
                // The row you already are is shown, so the list answers «who am
                // I» as well as «who could I be» - but it is not a button.
                IsEnabled = StudioProfileChoices.IsASwitch(choice),
            };

            StudioProfileCredential credential = choice.Credential;
            item.Click += async (_, _) =>
            {
                if (credential == StudioProfileCredential.Pin)
                    await EnterBotStateAsync();
                else
                    await VerifyOwnerOnSeatedDeviceAsync();
            };
            yield return item;
        }
    }

    private void PopulateAccountMenu(ContextMenu menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        menu.Items.Clear();

        // 🔴 THE PROFILES COME FIRST, BECAUSE CHOOSING WHO YOU ARE IS THE WHOLE
        // INTERACTION. The owner replaced three device-state buttons with this
        // one list: «Би зүгээр л өөрийнхөө профайлыг сонгоод тэр дээрээ пасспортоо
        // хийгээд бот төлвөөс бүрэн чөлөөлөгдөж үндсэн эзэмшигчээрээ
        // нэвтэрчихмээр байнашт».
        foreach (MenuItem row in BuildProfileChoiceItems())
            menu.Items.Add(row);
        if (menu.Items.Count > 0)
            menu.Items.Add(new Separator());

        foreach (MenuItem item in BuildBotMenuItems())
            menu.Items.Add(item);

        if (account.IsSignedIn && !ActingAsBot)
            menu.Items.Add(BuildSignatureMenuItem());

        menu.Items.Add(new Separator());
        var signOut = new MenuItem
        {
            Header = account.IsSignedIn ? "Гарах" : "Нэвтрэх",
        };
        signOut.Click += async (_, _) => await ToggleAccountAsync();
        menu.Items.Add(signOut);
    }

    /// <summary>
    /// Whether this device's identity is currently readable by the other
    /// products. Held so the failure is reported on the way down rather than
    /// on every refresh - a message repeated on every menu click is one
    /// people learn to scroll past.
    /// </summary>
    private bool ssoIdentityPublished = true;

    private void UpdateAccountUi()
    {
        StudioAccountSession? session = account.Current;
        // Erk-S Sync writes CGA shared-file changes as whoever Studio is acting as (the bot
        // only in bot mode); signed out, the last one stands.
        // The bot is written only once bot mode is really in force - a bot session issued, or
        // another owner signed in on this seat. Studio starting up, the PIN screen and a token
        // refresh all pass through «nobody signed in» for a moment: nothing is written then, and
        // the last identity stands (К4, 2026-10-26: the owner's drawing locked as the bot).
        bool actingAsBot = ActingAsBot;
        if (actingAsBot ? session is not null || account.HasBotSession : session is not null)
        {
            StudioBotDeviceState? seat = StudioBotDeviceStateStore.Read();
            ErkS.Sync.Core.SyncActiveIdentity.Write(ErkS.Sync.Core.SyncHome.Default(), new ErkS.Sync.Core.SyncActiveIdentity
            {
                ActingAsBot = actingAsBot,
                BotId = actingAsBot ? seat?.BotId ?? "" : "",
                AccountEmail = session?.Email ?? "",
            });
        }
        ResetAccountBoundNotificationState();
        ResetAccountBoundCompanyCatalog();
        state.ConfigureSourceRuntimeContext(
            session?.Email,
            StudioDeviceIdentity.Fingerprint);
        // The seat is device state and must survive the session changing, so
        // it is re-applied every time the signed-in person does.
        ApplyDeviceSeat();
        string displayName = session is null ? "" : AccountDisplayName(session);
        // A seated machine says so wherever the account is shown. Without it a
        // bot device looks exactly like an ordinary one, and the person at it
        // has no way to tell which identity their work is going out under.
        StudioBotDeviceState? seatedAs = StudioBotDeviceStateStore.Read();

        // The other Erk-S products no longer sign in for themselves - they
        // read this device's identity. Published from here because this is
        // the one place that sees BOTH halves of it, the signed-in person
        // and the machine's seat, and the record is the pair. Publishing
        // from either side alone would keep overwriting the other.
        (string? ssoBotId, string? ssoOrganizationId) = SsoSeat(seatedAs);
        bool ssoPublished = !accountRestoreTried && session is null && unlockedSeatIdentity is null
            ? ssoIdentityPublished // nothing said before the saved sign-in is tried
            : account.PublishSsoIdentity(
                ssoBotId,
                ssoOrganizationId,
                unlockedSeatIdentity is not null);
        if (!ssoPublished && ssoIdentityPublished)
        {
            // Said once, on the way down. A device that cannot publish its
            // identity has a consequence a person will otherwise meet as
            // four products refusing for no visible reason.
            // The sentence comes from the shared catalogue rather than from
            // here, so the person reads the SAME words in Studio and in the
            // plugin that is about to refuse. Two wordings for one situation is
            // how somebody concludes they are looking at two problems.
            SetStatus(
                StudioSsoRefusalCatalogue.MessageMn("sso_store_unavailable") +
                " AutoCAD, Revit, 3ds Max дээрх Erk-S хэрэгслүүд лиценз таньж чадахгүй.");
        }
        ssoIdentityPublished = ssoPublished;
        // 🔴 THIS LINE USED TO ASK «DOES THIS MACHINE HOLD A SEAT» AND PRINT
        // THE BOT'S NAME WHENEVER IT DID - so an owner signing in on their own
        // seated machine saw «Бот: <name>» and their own name pushed into a
        // tooltip, and read it as the sign-in not having taken. The seat is a
        // fact about the DEVICE; this line answers WHO IS ACTING. The rule now
        // lives where it can be stated in a test.
        AccountIdentityKind identity = StudioAccountIdentityLine.For(
            ownerSessionInHand: session is not null,
            deviceHoldsSeat: seatedAs is not null,
            seatUnlocked: unlockedSeatIdentity is not null);

        accountStatusText.Text = identity switch
        {
            AccountIdentityKind.SignedOut => "Нэвтрээгүй",
            AccountIdentityKind.Person or AccountIdentityKind.PersonOnSeatedDevice => displayName,
            _ => "Бот: " + seatedAs!.DisplayName,
        };
        // 🔴 THE MASTHEAD IS DRIVEN BY THE SAME VALUE AS THE ACCOUNT LINE, so the
        // two cannot disagree. They did: the corner said «CLOUD ERA» in every
        // state while the machine acted as a seat, and the owner read the window
        // as their own for hours.
        StudioActingIdentity acting = StudioActingIdentityBadge.Of(
            seatedAsBot: identity is AccountIdentityKind.SeatActing or AccountIdentityKind.SeatLocked,
            botDisplayName: seatedAs?.DisplayName,
            ownerDisplayName: displayName);
        mastheadIdentityText.Text = acting.IsBot
            ? acting.Mark + " · " + acting.Name
            : "CLOUD ERA";
        mastheadIdentityText.Foreground = acting.IsBot
            ? StudioTheme.AccentBrush
            : StudioTheme.MutedTextBrush;

        accountLicenseText.Text = identity switch
        {
            AccountIdentityKind.SignedOut => "Cloud ERA",
            AccountIdentityKind.Person => string.IsNullOrWhiteSpace(session!.LicenseType)
                ? "Cloud ERA"
                : session.LicenseType,
            // The seat did not go away because a person signed in, and the
            // promise that a seated machine says so holds here too - said as
            // what it is, a property of the machine, under the person's name
            // rather than in place of it.
            AccountIdentityKind.PersonOnSeatedDevice =>
                "ботын суудалтай төхөөрөмж · «" + seatedAs!.DisplayName + "»",
            AccountIdentityKind.SeatLocked => "түгжээтэй",
            // Who is appointed to the seat, when the seat has said. Two
            // different facts: the seat is the organisation's, the person
            // behind it is a member who can change without the seat moving.
            _ => botSeatMember is null
                ? "төхөөрөмжийн суудал · гишүүн томилогдоогүй"
                : "гишүүн: " +
                    StudioActingIdentityBadge.NamedOrUnknown(botSeatMember.DisplayName),
        };
        accountStatusText.ToolTip = identity switch
        {
            AccountIdentityKind.SignedOut => null,
            AccountIdentityKind.Person => "Cloud ERA бүртгэл",
            AccountIdentityKind.PersonOnSeatedDevice =>
                "Cloud ERA бүртгэл · энэ төхөөрөмж «" + seatedAs!.DisplayName +
                "» ботын суудалтай хэвээр",
            _ => "Энэ төхөөрөмж ботын суудал",
        };
        accountStatusText.Foreground = StudioTheme.TextBrush;
        accountLicenseText.Foreground = StudioAccountIdentityLine.ShowsDeviceSeat(identity)
            ? StudioTheme.AccentBrush
            : session is null ? StudioTheme.WarningBrush : StudioTheme.SuccessBrush;
        accountButton.ToolTip = session is null
            ? "Cloud ERA бүртгэлээр нэвтрэх"
            : "Бүртгэлийн сонголт";
        accountAvatarInitials.Text = session is null ? "" : Initials(displayName);
        if (session is null)
        {
            accountAvatarImage.Source = null;
            accountAvatarImage.Visibility = Visibility.Collapsed;
            loadedProfileImageKey = "";
            requestedProfileImageKey = "";
        }
        else
        {
            string profileImageKey = ProfileImageKey(session);
            if (!string.IsNullOrWhiteSpace(loadedProfileImageKey) &&
                !profileImageKey.Equals(loadedProfileImageKey, StringComparison.Ordinal))
            {
                accountAvatarImage.Source = null;
                accountAvatarImage.Visibility = Visibility.Collapsed;
                loadedProfileImageKey = "";
            }
            if (!accountAvatarLoading &&
                !profileImageKey.Equals(loadedProfileImageKey, StringComparison.Ordinal) &&
                !profileImageKey.Equals(requestedProfileImageKey, StringComparison.Ordinal))
            {
                requestedProfileImageKey = profileImageKey;
                _ = LoadAccountAvatarAsync(session, profileImageKey);
            }
            if (!ActingAsBot)
                _ = RefreshSignatureFromAccountAsync(session);
        }
        RefreshFoundationEditUi();
        RefreshTeamActionUi();
        RefreshSyncUi();
        if (activePage == StudioPage.Sources && state.HasOpenProject)
        {
            RefreshSourceDetails();
            RefreshSourceSheetActionState();
        }
        if (activePage == StudioPage.Albums && state.HasOpenProject)
        {
            RefreshAlbumWorkspace();
        }
        if (activePage == StudioPage.Surveys && state.HasOpenProject)
        {
            // The other half: already standing on the page when a project opens.
            RefreshSurveyWorkspace();
        }
        if (activePage == StudioPage.Companies)
        {
            RefreshCompanyProjectActionUi();
            _ = RefreshCompaniesAsync();
        }
        UpdateProjectChatWidgetVisibility();
    }

    private UIElement BuildAccountAvatar()
    {
        if (accountAvatarHost.Children.Count == 0)
        {
            accountAvatarHost.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 32,
                Height = 32,
                Fill = StudioTheme.PanelAltBrush,
                StrokeThickness = 0,
            });
            accountAvatarHost.Children.Add(accountAvatarInitials);
            accountAvatarImage.Clip = new EllipseGeometry(new Rect(0, 0, 32, 32));
            accountAvatarHost.Children.Add(accountAvatarImage);
        }
        return accountAvatarHost;
    }

    private async Task LoadAccountAvatarAsync(StudioAccountSession requestedSession, string requestedProfileImageKeyValue)
    {
        accountAvatarLoading = true;
        try
        {
            byte[]? bytes = await account.GetProfileImageAsync();
            StudioAccountSession? currentSession = account.Current;
            if (bytes is null || currentSession is null ||
                currentSession.Email != requestedSession.Email ||
                !ProfileImageKey(currentSession).Equals(requestedProfileImageKeyValue, StringComparison.Ordinal))
            {
                return;
            }
            using var stream = new MemoryStream(bytes, writable: false);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            accountAvatarImage.Source = bitmap;
            accountAvatarImage.Visibility = Visibility.Visible;
            loadedProfileImageKey = requestedProfileImageKeyValue;
        }
        catch (Exception exception) when (exception is StudioAccountException or HttpRequestException or NotSupportedException)
        {
            SetStatus("Profile зураг ачаалагдсангүй: " + exception.Message);
        }
        finally
        {
            accountAvatarLoading = false;
        }
    }

    // The letter avatar and the fallback name are drawn in the sign-in window
    // too now. One copy of each rule, kept where both can reach it - a second
    // copy is how two screens come to disagree about the same person.
    private static string Initials(string displayName) =>
        StudioAccountDisplay.Initials(displayName);

    private static string AccountDisplayName(StudioAccountSession session) =>
        StudioAccountDisplay.NameOrFallback(
            session.DisplayName,
            session.Email,
            "Миний бүртгэл");

    private static string AccountActorName(StudioAccountSession session)
    {
        string displayName = session.DisplayName.Trim();
        return string.IsNullOrWhiteSpace(displayName) ||
               displayName.Equals(session.Email, StringComparison.OrdinalIgnoreCase)
            ? "Бүртгэлтэй хэрэглэгч"
            : displayName;
    }

    private static string ProfileImageKey(StudioAccountSession session)
    {
        string path = string.IsNullOrWhiteSpace(session.ProfileImageUrl)
            ? "/api/studio/profile/photo"
            : session.ProfileImageUrl;
        return session.ServerUrl.TrimEnd('/') + path;
    }

    private ProjectCreationRequest AttachAccountIdentity(ProjectCreationRequest request) => new()
    {
        Code = request.Code,
        Name = request.Name,
        Description = request.Description,
        ProjectType = request.ProjectType,
        InitialStageType = request.InitialStageType,
        InitialStageName = request.InitialStageName,
        ClientType = request.ClientType,
        Channel = ProjectCreationChannels.Studio,
        InitiatorType = request.InitiatorType,
        InitiatorOrganizationId = request.InitiatorOrganizationId,
        InitiatorOrganizationName = request.InitiatorOrganizationName,
        InitiatorUserId = account.Current!.Email,
        InitiatorDisplayName = AccountActorName(account.Current),
        ClientName = request.ClientName,
        ClientEmail = request.ClientEmail,
        SiteAddress = request.SiteAddress,
    };

    private static ProjectRow ToProjectRow(ProjectCatalogItem project) => new(
        project.ProjectCode,
        project.DisplayName,
        ProjectStageLabel(project.StageName),
        ProjectCreatorLabel(project.InitiatorType, project.InitiatorOrganization),
        project.DesignOrganization,
        ProjectConnectionLabel(project),
        project.ProjectPath,
        project.IsLegacyProject,
        project.ProjectId,
        false,
        false,
        [])
    {
        UpdatedAtUtc = new DateTimeOffset(
            DateTime.SpecifyKind(project.LastWriteTimeUtc, DateTimeKind.Utc)),
    };

    private static string ProjectStageLabel(string stage)
    {
        string value = (stage ?? "").Trim();
        if (value.Equals(ProjectWorkspace.ConceptDesignStage, StringComparison.OrdinalIgnoreCase) ||
            value.Equals("Concept Design", StringComparison.OrdinalIgnoreCase))
        {
            return "Загвар зураг";
        }
        if (value.Equals("WorkingDesign", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("DetailedDesign", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("Working Design", StringComparison.OrdinalIgnoreCase))
        {
            return "Ажлын зураг";
        }
        // Every project type declares its stages with a Mongolian label. Falling
        // through to the raw id put "planning-task" and "working-drawings" in
        // front of the user beside properly named stages.
        string? label = StudioProjectTypeRegistry.All
            .SelectMany(type => type.Stages)
            .FirstOrDefault(stage => stage.Id.Equals(value, StringComparison.OrdinalIgnoreCase))
            ?.Label;
        if (!string.IsNullOrWhiteSpace(label))
            return label;

        return string.IsNullOrWhiteSpace(value) ? "Үе шат тодорхойгүй" : value;
    }

    private static string SafePathSegment(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string safe = new(value.Trim().Select(character => invalid.Contains(character) ? '_' : character).ToArray());
        safe = safe.Trim('.', ' ');
        return string.IsNullOrWhiteSpace(safe) ? "project" : safe;
    }

    private async Task OpenProjectAsync(string path)
    {
        if (!EnsureWorkspaceLifecycleChangeAllowed() ||
            projectOpenInProgress)
            return;

        // Hiding a row is not a boundary: a path can be reached from a recent
        // list, a command line, or a file dialog. The seat is checked here too,
        // where opening actually happens.
        if (!SeatMayOpen(serverProjectId: null, path))
            return;

        projectOpenInProgress = true;
        try
        {
            await UpdateProjectOpenProgressAsync(12, "Төслийн локал мэдээллийг уншиж байна...");
            await Task.Run(() => SuppressProjectReplacedUiBind(() => state.OpenProject(path)));
            await UpdateProjectOpenProgressAsync(52, "Төслийн мэдээллийг дэлгэцэд бэлтгэж байна...");
            EnterProjectWorkspace();
            await UpdateProjectOpenProgressAsync(86, "Төслийн ажлын орчныг нээж байна...");
            DiscardStaleCanonicalTitleBlockPreview();
            lastAlbumPath = ResolveCurrentProjectAlbumPath();
            if (state.Project.Cloud.Origin.Equals(ProjectOrigins.Cloud, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(state.Project.Cloud.ServerProjectId))
            {
            }
            SetStatus(state.LastOpenMigratedLegacyProject
                ? $"Legacy project шинэ workspace болсон. Эх файл хэвээр: {path}"
                : $"Төсөл нээгдлээ: {state.ProjectPath}");
            StudioOperationContext openContext = CaptureOperationContext();
            await RescanOpenedProjectPackagesAsync(
                state.Project.ProjectId,
                state.ProjectPath);
            if (!IsOperationContextCurrent(openContext))
                return;
            await RefreshCurrentProjectCloudAccessAsync();
            if (!IsOperationContextCurrent(openContext))
                return;
            await RelinkMovedSourcesAsync();
            await UpdateProjectOpenProgressAsync(100, "Төсөл нээгдлээ.");
            // What Noorog delivered while the project was closed - after the open, never holding it up.
            _ = dispatcher.BeginInvoke(new Action(() => _ = FetchNoorogDeliveriesAfterOpenAsync()), DispatcherPriority.ApplicationIdle);
        }
        catch (Exception exception)
        {
            SetStatus($"Төсөл нээхэд алдаа: {exception.Message}");
        }
        finally
        {
            await HideProjectOpenProgressAsync();
            projectOpenInProgress = false;
        }
    }

    private async Task UpdateProjectOpenProgressAsync(double value, string message)
    {
        projectOpenProgressBar.Visibility = Visibility.Visible;
        projectOpenProgressBar.Value = Math.Clamp(value, 0, 100);
        SetStatus(message);
        await Dispatcher.Yield(DispatcherPriority.Render);
    }

    private async Task HideProjectOpenProgressAsync()
    {
        await Dispatcher.Yield(DispatcherPriority.Render);
        await Task.Delay(120);
        projectOpenProgressBar.Visibility = Visibility.Collapsed;
        projectOpenProgressBar.Value = 0;
    }

    private void SuppressProjectReplacedUiBind(Action action)
    {
        Interlocked.Increment(ref projectReplacedUiBindSuppressionDepth);
        try
        {
            action();
        }
        finally
        {
            Interlocked.Decrement(ref projectReplacedUiBindSuppressionDepth);
        }
    }

    private async Task RescanOpenedProjectPackagesAsync(string projectId, string? projectPath)
    {
        if (sourceRefreshInProgress)
            return;

        StudioOperationContext operationContext = CaptureOperationContext();
        sourceRefreshInProgress = true;
        RefreshSyncUi();
        try
        {
            IReadOnlyList<SheetPackageCheckpoint> checkpoints =
                state.CurrentSourcePackageCheckpoints();
            SheetIntakeScanResult scan = await Task.Run(() =>
                state.Intake.RescanCurrentSnapshots(checkpoints));
            if (!IsOperationContextCurrent(operationContext) ||
                !state.Project.ProjectId.Equals(
                    projectId,
                    StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(
                    state.ProjectPath,
                    projectPath,
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (scan.ErrorCount > 0)
            {
                SetStatus($"Source background scan: {scan.ErrorCount} алдаа илэрлээ.");
            }
            else
            {
                // 🔴 A DELIVERY DROPPED HERE USED TO SAY NOTHING AT ALL. A manifest
                // sitting in a watched folder whose source id disagrees with that folder's
                // registration is counted and passed over - not absorbed, not rejected, no
                // error, no quarantine entry. The scan ends with ErrorCount == 0 and the
                // only thing reaching the owner is «Хүлээн авсан: 0 sheet» with no reason
                // attached to it. The number was already being computed; it had no reader.
                //
                // ⚠ AND THE FILE SAID IT WAS VISIBLE: beside UnattributedManifestCount,
                // «the compatibility is deliberate, the silence was not - ... so the count
                // makes that visible». Nothing read it. The sentence was true of the
                // counter and false of the product.
                //
                // ⚠ SkippedHistoricalManifestCount is deliberately NOT here: superseded
                // deliveries are MEANT to be passed over - 48 of them in one folder the
                // owner reported - so printing it would put a large number on every
                // ordinary scan and train the reader to ignore this line.
                // ⚠ REJECTIONS TOO, AND THEY WERE THE OTHER HALF OF THE ASYMMETRY. A
                // package that loads but fails verification is refused by the library and
                // recorded in quarantine - and BuildSourceRefreshSummary, which the manual
                // refresh uses, has always said so. Only this startup path stayed quiet,
                // so the same loss was visible or invisible depending on how the scan was
                // started. The two paths now name the same three losses.
                if (scan.SkippedForeignManifestCount > 0 ||
                    scan.UnattributedManifestCount > 0 ||
                    scan.RejectedPackageCount > 0)
                {
                    SetStatus(
                        $"Source scan: {scan.SkippedForeignManifestCount} багц өөр эх " +
                        $"үүсвэрийнх гэж алгасагдав, {scan.UnattributedManifestCount} эзэнгүй багц " +
                        "авсан. Алгасагдсан багцын хуудас номын санд ОРООГҮЙ — хавтас ба эх " +
                        $"үүсвэрийн хамаарлыг шалгана уу. Татгалзагдсан: {scan.RejectedPackageCount}.");
                }

                // 🔴 AND THE READING THAT MAKES THE ZEROES MEAN SOMETHING. All three
                // counts above are produced BY a scan, and a scan only visits folders that
                // are being watched - so a source nothing watches reports zero of
                // everything, exactly like a healthy one. Said separately because it is a
                // different fact: not «something was lost» but «nothing was looked at».
                IReadOnlyList<string> dark = state.UnwatchedSourceNames();
                if (dark.Count > 0)
                {
                    SetStatus(
                        $"⚠ {dark.Count} эх үүсвэр АЖИГЛАГДАХГҮЙ байна: " +
                        $"{string.Join(", ", dark)}. Шинэ хүргэлт ирсэн ч уншигдахгүй — " +
                        "төслөө дахин нээх эсвэл эх үүсвэрийн хуудснаас шинэчлэнэ үү.");
                }

                if (scan.SilentlyHydratedManifestCount > 0 && activePage == StudioPage.Sources)
                    RefreshSourceWorkspace();
            }
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            if (state.HasOpenProject &&
                state.Project.ProjectId.Equals(projectId, StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("Source background scan алдаа: " + exception.Message);
            }
        }
        finally
        {
            sourceRefreshInProgress = false;
            RefreshSyncUi();
        }
    }

    private void EnterProjectWorkspace(StudioPage startPage = StudioPage.Foundation)
    {
        projectWorkspaceOpen = true;
        RefreshOpenProjectCompanyFromLocalCache();
        BindProjectToUi();
        RebuildNavigation();
        SelectPage(startPage);
    }

    private UIElement BuildFoundationPage()
    {
        var root = new DockPanel { Margin = new Thickness(18) };
        var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        foundationEditButton.Click += (_, _) => BeginFoundationEdit();
        foundationSaveButton.Click += async (_, _) => await SaveFoundationChangesAsync();
        foundationCancelButton.Click += (_, _) => CancelFoundationEdit();
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        actions.Children.Add(foundationCancelButton);
        actions.Children.Add(foundationSaveButton);
        actions.Children.Add(foundationEditButton);
        DockPanel.SetDock(actions, Dock.Right);
        toolbar.Children.Add(actions);
        toolbar.Children.Add(StudioWidgets.CreateTitle("Төслийн мэдээлэл"));
        DockPanel.SetDock(toolbar, Dock.Top);
        root.Children.Add(toolbar);

        UIElement overview = BuildProjectOverview();
        DockPanel.SetDock(overview, Dock.Top);
        root.Children.Add(overview);

        foundationEditTabs = new TabControl
        {
            Background = StudioTheme.WindowBackgroundBrush,
            Foreground = StudioTheme.TextBrush,
            BorderBrush = StudioTheme.BorderBrush,
            // A TabControl centres its content by default, which floated the
            // form into the middle of an otherwise empty page.
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        foundationEditTabs.Items.Add(new TabItem { Header = "Төслийн мэдээлэл", Content = BuildInitiationBasisTab() });
        foundationEditTabs.Items.Add(new TabItem { Header = "Уялдаа, баталгаажуулалт", Content = BuildPlanningTaskTab() });

        // The record is what a project shows; the form is what editing it
        // looks like. Both live here and only one is on screen at a time.
        var body = new Grid();
        body.Children.Add(BuildProjectRecordView());
        body.Children.Add(foundationEditTabs);
        root.Children.Add(body);
        RefreshFoundationEditUi();
        return root;
    }

    private UIElement BuildInitiationBasisTab()
    {
        projectTypeBox.ItemsSource = StudioProjectTypeRegistry.All;
        projectTypeBox.DisplayMemberPath = nameof(IStudioProjectTypeDefinition.Label);
        projectTypeBox.SelectionChanged += (_, _) => RefreshExistingProjectStageOptions();
        var form = FoundationForm();
        form.Children.Add(StudioWidgets.CreateFormRow("Төслийн код", projectCodeBox));
        form.Children.Add(StudioWidgets.CreateFormRow("ЕГ шифр", generalDesignCipherBox));
        form.Children.Add(StudioWidgets.CreateFormRow("ТГ шифр", technicalDesignCipherBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Хуудасны огноо", sheetDatePicker));
        form.Children.Add(StudioWidgets.CreateFormRow("Төслийн нэр", projectNameBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Төслийн төрөл", projectTypeBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Үе шат", projectStageBox));
        cornerTableBox.ItemsSource = ProjectCornerTableChoices.All;
        cornerTableBox.SelectionChanged += (_, _) => RefreshCornerTableHint();
        form.Children.Add(StudioWidgets.CreateFormRow("Булангийн хүснэгт", cornerTableBox));
        form.Children.Add(cornerTableHint);
        // 🔴 THE COVER IS NO LONGER CHOSEN. Three styles were offered and a project
        // that had never chosen got the oldest of them - which is what the owner
        // was actually being handed. «Толгой эргүүлсэн өмнөх хувилбар болон А4
        // хувилбарыг бүрэн хасаад зөвхөн шинэ А3 форматыг загвар зурагт
        // СОНГОЛТГҮЙ үүсгэдэг болго.» No choice means no wrong choice.
        form.Children.Add(StudioWidgets.CreateFormRow("Үндэслэлийн төрөл", basisSourceBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Хүсэлтийн дугаар", requestNumberBox));
        form.Children.Add(StudioWidgets.CreateSectionHeader("Байршил"));
        form.Children.Add(BuildSiteLocationEditor());
        // The typed line stays. It is what every project on disk has, it is what
        // is shown while no catalogue has been downloaded, and it is never
        // parsed into the chosen fields above it.
        // 🔴 «Нэмэлт», not «Төслийн хаяг». The address itself is composed from
        // the chosen aimag/sum/bag - the user asked for exactly that - so this
        // field carries only what a location cannot say. Leaving it named
        // «Төслийн хаяг» beside a picker that produces the address is how two
        // sources of truth get created and then disagree.
        form.Children.Add(StudioWidgets.CreateFormRow(
            "Нэмэлт хаяг (гудамж, байр)", siteAddressBox));
        form.Children.Add(siteAddressComposed);
        form.Children.Add(StudioWidgets.CreateFormRow("Газрын холбоос", landReferenceBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Эх байгууллага", basisSourceOrganizationBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Товч мэдээлэл", basisSummaryBox));
        form.Children.Add(BuildProjectCompanyAssignmentSection());
        form.Children.Add(StudioWidgets.CreateFormRow("Cloud ERA", cloudLinkText));
        return StudioWidgets.CreateScrollHost(form);
    }

    private UIElement BuildClientTypeEditor()
    {
        if (!clientEditorInitialized)
        {
            clientTypeBox.ItemsSource = new[]
            {
                new ClientTypeOption("Иргэн", ProjectClientTypes.Citizen),
                new ClientTypeOption("Байгууллага", ProjectClientTypes.Organization),
                new ClientTypeOption("Төрийн байгууллага", ProjectClientTypes.GovernmentAuthority),
            };
            clientTypeBox.SelectionChanged += (_, _) => RefreshClientLogoEditor();
            clientChooseLogoButton.Click += (_, _) => ChooseClientLogo();
            clientRemoveLogoButton.Click += (_, _) => RemoveClientLogo();
            clientEditorInitialized = true;
        }

        return clientTypeBox;
    }

    private UIElement BuildClientLogoEditor()
    {
        var details = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
        details.Children.Add(clientLogoText);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 7, 0, 0),
        };
        actions.Children.Add(clientChooseLogoButton);
        actions.Children.Add(clientRemoveLogoButton);
        details.Children.Add(actions);

        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(clientLogoPreview);
        panel.Children.Add(details);
        return panel;
    }

    private string SelectedClientType
    {
        get
        {
            if (clientTypeBox.SelectedItem is ClientTypeOption option)
                return option.Value;
            if (!state.HasOpenProject)
                return ProjectClientTypes.Citizen;

            ProjectInitiationBasis basis = state.Project.Foundation.InitiationBasis;
            return ProjectClientTypes.ResolveStoredType(
                basis.ClientType,
                basis.ClientOrganizationSnapshot);
        }
    }

    private void SelectClientType(string? value)
    {
        if (!clientEditorInitialized)
            _ = BuildClientTypeEditor();
        string normalized = ProjectClientTypes.Recognize(value);
        clientTypeBox.SelectedItem = clientTypeBox.Items
            .OfType<ClientTypeOption>()
            .FirstOrDefault(option => option.Value.Equals(normalized, StringComparison.Ordinal));
        if (clientTypeBox.SelectedItem is null && clientTypeBox.Items.Count > 0)
            clientTypeBox.SelectedIndex = 0;
    }

    private void ChooseClientLogo()
    {
        if (!foundationEditMode || !ProjectClientTypes.UsesLogo(SelectedClientType))
            return;

        var dialog = new OpenFileDialog
        {
            Title = "Захиалагч байгууллагын лого сонгох",
            Filter = "Зургийн файл (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg",
            Multiselect = false,
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(Window.GetWindow(Root)) != true)
            return;

        pendingClientLogoPath = dialog.FileName;
        clientLogoRemovalPending = false;
        RefreshClientLogoEditor();
    }

    private void RemoveClientLogo()
    {
        if (!foundationEditMode)
            return;
        pendingClientLogoPath = "";
        clientLogoRemovalPending = true;
        RefreshClientLogoEditor();
    }

    private void RefreshClientLogoEditor()
    {
        bool usesLogo = ProjectClientTypes.UsesLogo(SelectedClientType);
        bool editable = foundationEditMode && !foundationSaveInProgress && usesLogo;
        if (clientNameRow is not null)
            clientNameRow.Visibility = Visibility.Visible;
        if (clientNameLabel is not null)
            clientNameLabel.Text = ProjectClientTypes.ClientNameFieldLabel(SelectedClientType);
        if (clientRepresentativePositionRow is not null)
            clientRepresentativePositionRow.Visibility = usesLogo ? Visibility.Visible : Visibility.Collapsed;
        if (clientRepresentativeNameRow is not null)
            clientRepresentativeNameRow.Visibility = usesLogo ? Visibility.Visible : Visibility.Collapsed;
        clientRepresentativePositionBox.IsReadOnly = !editable;
        clientRepresentativeNameBox.IsReadOnly = !editable;
        clientChooseLogoButton.IsEnabled = editable;
        clientRemoveLogoButton.IsEnabled = editable &&
            (!string.IsNullOrWhiteSpace(pendingClientLogoPath) ||
             (!clientLogoRemovalPending && state.HasOpenProject &&
              !string.IsNullOrWhiteSpace(state.Project.Foundation.InitiationBasis
                  .ClientOrganizationSnapshot.LogoPath)));

        if (!usesLogo)
        {
            clientLogoPreview.Source = null;
            clientLogoPreview.Visibility = Visibility.Collapsed;
            clientLogoText.Text = "Иргэн захиалагчийн логоны нүд нүүр хуудсанд хоосон байна.";
            return;
        }

        CompanyProfile clientOrganization = state.HasOpenProject
            ? state.Project.Foundation.InitiationBasis.ClientOrganizationSnapshot
            : new CompanyProfile();
        string storedPath = state.HasOpenProject && !clientLogoRemovalPending
            ? clientOrganization.LogoPath
            : "";
        string path = string.IsNullOrWhiteSpace(pendingClientLogoPath)
            ? ResolveClientLogoPath(storedPath)
            : pendingClientLogoPath;
        clientLogoText.Text = !string.IsNullOrWhiteSpace(pendingClientLogoPath)
            ? Path.GetFileName(pendingClientLogoPath)
            : string.IsNullOrWhiteSpace(storedPath)
                ? "Лого сонгоогүй"
                : ProjectAssetDisplayName.Resolve(
                    clientOrganization.LogoOriginalFileName,
                    storedPath,
                    "Захиалагчийн лого");
        clientLogoPreview.Source = LoadLocalBitmap(path);
        clientLogoPreview.Visibility = clientLogoPreview.Source is null
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private string ResolveClientLogoPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "";
        if (Path.IsPathRooted(path) || string.IsNullOrWhiteSpace(state.ProjectPath))
            return path;
        try
        {
            return ProjectWorkspacePaths.ResolveInsideProject(state.ProjectPath, path);
        }
        catch
        {
            return "";
        }
    }

    private static BitmapSource? LoadLocalBitmap(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private UIElement BuildPlanningTaskTab()
    {
        var form = FoundationForm();
        form.Children.Add(StudioWidgets.CreateFormRow("АТД дугаар", atdNumberBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Олгосон байгууллага", atdAuthorityBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Төлөв", atdStatusBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Шаардлага, нөхцөл", atdSummaryBox));
        form.Children.Add(StudioWidgets.CreateSectionHeader("АТД-ийн батлагдсан хуулбар"));
        form.Children.Add(BuildAtdDocumentEditor());
        return StudioWidgets.CreateScrollHost(form);
    }

    private UIElement BuildProjectCompanyAssignmentSection()
    {
        var form = new StackPanel();
        form.Children.Add(StudioWidgets.CreateSectionHeader("Зураг төсөл боловсруулагч байгууллага"));
        companyAssignmentText.FontSize = 15;
        companyAssignmentText.FontWeight = FontWeights.SemiBold;
        companyAssignmentText.Foreground = StudioTheme.TextBrush;
        companyAssignmentText.Margin = new Thickness(0, 0, 0, 4);
        form.Children.Add(companyAssignmentText);
        companyAssignmentPolicyText.Foreground = StudioTheme.MutedTextBrush;
        companyAssignmentPolicyText.Margin = new Thickness(0, 0, 0, 10);
        form.Children.Add(companyAssignmentPolicyText);

        projectCompanyLibraryButton.HorizontalAlignment = HorizontalAlignment.Left;
        projectCompanyLibraryButton.Click += (_, _) => OpenCompanyLibraryForProject();
        form.Children.Add(projectCompanyLibraryButton);

        companyDocumentAvailabilityText.Foreground = StudioTheme.MutedTextBrush;
        companyDocumentAvailabilityText.Margin = new Thickness(0, 10, 0, 0);
        companyDocumentAvailabilityText.TextWrapping = TextWrapping.Wrap;
        form.Children.Add(companyDocumentAvailabilityText);

        form.Children.Add(StudioWidgets.CreateHint(
            "Компанийн project snapshot нь нүүр хуудас, компанийн мэдээллийн хуудас болон булангийн хүснэгтэд автоматаар хэрэглэгдэнэ. Задгай profile болон эх файлууд энэ төсөлд нээгдэхгүй."));
        return form;
    }

    private UIElement BuildParticipantsPage()
    {
        var root = new DockPanel { Margin = new Thickness(18) };
        var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        participantsEditButton.Click += (_, _) => BeginFoundationEdit(focusProjectName: false);
        participantsSaveButton.Click += async (_, _) => await SaveFoundationChangesAsync();
        participantsCancelButton.Click += (_, _) => CancelFoundationEdit();
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        actions.Children.Add(participantsCancelButton);
        actions.Children.Add(participantsSaveButton);
        actions.Children.Add(participantsEditButton);
        DockPanel.SetDock(actions, Dock.Right);
        toolbar.Children.Add(actions);
        toolbar.Children.Add(StudioWidgets.CreateTitle("Төслийн оролцогчид"));
        DockPanel.SetDock(toolbar, Dock.Top);
        root.Children.Add(toolbar);

        var tabs = new TabControl
        {
            Background = StudioTheme.WindowBackgroundBrush,
            Foreground = StudioTheme.TextBrush,
            BorderBrush = StudioTheme.BorderBrush,
        };
        tabs.Items.Add(new TabItem { Header = "Захиалагч тал", Content = BuildClientParticipantsTab() });
        tabs.Items.Add(new TabItem { Header = "Боловсруулагч тал", Content = BuildDesignParticipantsTab() });
        tabs.Items.Add(new TabItem { Header = "Баталгаажуулагч тал", Content = BuildApprovalParticipantsTab() });
        root.Children.Add(tabs);
        return root;
    }

    private UIElement BuildClientParticipantsTab()
    {
        var form = FoundationForm();
        clientParticipantsSummaryText.Foreground = StudioTheme.MutedTextBrush;
        clientParticipantsSummaryText.Margin = new Thickness(0, 0, 0, 12);
        form.Children.Add(clientParticipantsSummaryText);
        form.Children.Add(StudioWidgets.CreateFormRow("Захиалагчийн төрөл", BuildClientTypeEditor()));
        clientNameRow = StudioWidgets.CreateFormRow("Захиалагчийн нэр", clientNameBox);
        clientNameLabel = (clientNameRow as Grid)?.Children.OfType<TextBlock>().FirstOrDefault();
        form.Children.Add(clientNameRow);
        form.Children.Add(StudioWidgets.CreateFormRow("Захиалагчийн и-мэйл", clientEmailBox));
        clientRepresentativePositionRow = StudioWidgets.CreateFormRow(
            "Төлөөлөгчийн албан тушаал",
            clientRepresentativePositionBox);
        clientRepresentativeNameRow = StudioWidgets.CreateFormRow(
            "Төлөөлөгчийн нэр",
            clientRepresentativeNameBox);
        form.Children.Add(clientRepresentativePositionRow);
        form.Children.Add(clientRepresentativeNameRow);
        form.Children.Add(StudioWidgets.CreateFormRow("Захиалагчийн лого", BuildClientLogoEditor()));
        form.Children.Add(StudioWidgets.CreateHint(
            "Энд хадгалсан захиалагчийн мэдээлэл нүүр хуудас, альбум болон Cloud ERA төслийн мэдээлэлд нэг эх сурвалжаас хэрэглэгдэнэ."));
        return StudioWidgets.CreateScrollHost(form);
    }

    private UIElement BuildDesignParticipantsTab()
    {
        var form = FoundationForm();
        designParticipantsSummaryText.Foreground = StudioTheme.MutedTextBrush;
        designParticipantsSummaryText.Margin = new Thickness(0, 0, 0, 12);
        form.Children.Add(designParticipantsSummaryText);
        form.Children.Add(StudioWidgets.CreateSectionHeader("Төслийн архитектор"));
        form.Children.Add(BuildProjectArchitectAssignment());
        form.Children.Add(StudioWidgets.CreateSectionHeader("Төслийн баг"));
        form.Children.Add(BuildTeamActions());
        ConfigureParticipantsList();
        form.Children.Add(participantsList);
        return StudioWidgets.CreateScrollHost(form);
    }

    private UIElement BuildApprovalParticipantsTab()
    {
        var form = FoundationForm();
        form.Children.Add(BuildConceptApprovalEditor());
        form.Children.Add(StudioWidgets.CreateSectionHeader("Cloud ERA эрхтэй оролцогчид"));
        form.Children.Add(StudioWidgets.CreateHint(
            "Энэ жагсаалт нь төрийн байгууллагын төслийн эрх, гишүүнчлэлийн лавлагаа. БАТЛАВ, ЗӨВШӨӨРӨЛЦСӨН, ЗӨВШИЛЦСӨН, ХЯНАВ мөрүүд тусдаа утгатай хэвээр хадгалагдана."));
        ConfigureMemberList(atdParticipantsList);
        form.Children.Add(atdParticipantsList);
        return StudioWidgets.CreateScrollHost(form);
    }

    private UIElement BuildReportsPage()
    {
        var panel = new StackPanel { Margin = new Thickness(18), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(StudioWidgets.CreateTitle("Тайлан"));
        var view = new GridView();
        view.Columns.Add(new GridViewColumn { Header = "Төрөл", Width = 150, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(ReportRow.Type)) });
        view.Columns.Add(new GridViewColumn { Header = "Тайлан", Width = 390, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(ReportRow.Title)) });
        view.Columns.Add(new GridViewColumn { Header = "Төлөв", Width = 130, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(ReportRow.Status)) });
        view.Columns.Add(new GridViewColumn { Header = "Хувилбар", Width = 90, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(ReportRow.Version)) });
        reportsList.View = view;
        panel.Children.Add(reportsList);
        return StudioWidgets.CreateScrollHost(panel);
    }

    private UIElement BuildArchivePage()
    {
        var panel = new StackPanel { Margin = new Thickness(18), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(StudioWidgets.CreateTitle("Архив"));
        var view = new GridView();
        view.Columns.Add(new GridViewColumn { Header = "Төрөл", Width = 150, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(ArchiveRow.Type)) });
        view.Columns.Add(new GridViewColumn { Header = "Баримт", Width = 390, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(ArchiveRow.Title)) });
        view.Columns.Add(new GridViewColumn { Header = "Төлөв", Width = 130, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(ArchiveRow.Status)) });
        view.Columns.Add(new GridViewColumn { Header = "Архивласан", Width = 160, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(ArchiveRow.ArchivedAt)) });
        archiveList.View = view;
        panel.Children.Add(archiveList);
        return StudioWidgets.CreateScrollHost(panel);
    }

    private void BeginFoundationEdit(bool focusProjectName = true)
    {
        if (!state.HasOpenProject)
            return;
        if (!CanEditProjectInformation())
        {
            SetStatus("Таны project role төслийн мэдээлэл засварлах эрхгүй байна.");
            return;
        }

        foundationEditBaseConcurrencyToken = "";
        bool linked =
            state.Project.Cloud.Origin.Equals(
                ProjectOrigins.Cloud,
                StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(
                state.Project.Cloud.ServerProjectId);
        if (linked)
        {
            try
            {
                foundationEditBaseConcurrencyToken =
                    ProjectInformationSaveReconciler
                        .RequireCanonicalEditBaseToken(
                            ProjectInformationSaveReconciler.ResolveEditBaseToken(
                                state.Project.Cloud.ServerSnapshot));
            }
            catch (InvalidOperationException)
            {
                SetStatus(
                    "Төслийн мэдээллийн сервер суурь хувилбар байхгүй байна. " +
                    "Cloud Sync хийж шинэчилсний дараа Засварлахыг дахин нээнэ үү.");
                return;
            }
        }

        pendingClientLogoPath = "";
        clientLogoRemovalPending = false;
        BindFoundationFieldsToUi();
        foundationEditMode = true;
        StartAtdDocumentEdit();
        RefreshFoundationEditUi();
        if (focusProjectName)
        {
            projectNameBox.Focus();
            projectNameBox.CaretIndex = projectNameBox.Text.Length;
        }
        SetStatus("Засварлах төлөв нээгдлээ. Өөрчлөлтөө Хадгалах эсвэл Болих дарна уу.");
    }

    private void CancelFoundationEdit()
    {
        if (!foundationEditMode || foundationSaveInProgress)
            return;

        foundationEditMode = false;
        foundationEditBaseConcurrencyToken = "";
        pendingClientLogoPath = "";
        clientLogoRemovalPending = false;
        BindFoundationFieldsToUi();
        RefreshFoundationEditUi();
        SetStatus("Хадгалаагүй өөрчлөлтийг буцаалаа.");
    }

    private async Task SaveFoundationChangesAsync()
    {
        if (!state.HasOpenProject || !foundationEditMode || foundationSaveInProgress)
            return;
        StudioPage returnPage = activePage == StudioPage.Participants
            ? StudioPage.Participants
            : StudioPage.Foundation;
        if (string.IsNullOrWhiteSpace(projectNameBox.Text))
        {
            SetStatus("Төслийн нэр хоосон байж болохгүй.");
            projectNameBox.Focus();
            return;
        }
        if (string.IsNullOrWhiteSpace(clientNameBox.Text))
        {
            SetStatus(ProjectClientTypes.ClientNameFieldLabel(SelectedClientType) + " хоосон байж болохгүй.");
            clientNameBox.Focus();
            return;
        }
        if (!CanEditProjectInformation())
        {
            SetStatus("Таны project role төслийн мэдээлэл хадгалах эрхгүй байна.");
            return;
        }

        ProjectFoundationEditDraft draft;
        try
        {
            draft = CaptureFoundationEditDraft();
        }
        catch (Exception exception) when (
            exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            SetStatus("Захиалагчийн лого хадгалахад алдаа: " + exception.Message);
            return;
        }
        bool linked = state.Project.Cloud.Origin.Equals(ProjectOrigins.Cloud, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(state.Project.Cloud.ServerProjectId);
        bool shouldUploadClientLogo = linked &&
            !string.IsNullOrWhiteSpace(pendingClientLogoPath) &&
            ProjectClientTypes.UsesLogo(draft.ClientType) &&
            !string.IsNullOrWhiteSpace(draft.ClientLogoPath);
        bool shouldDeleteClientLogo = linked && clientLogoRemovalPending;
        bool foundationContentChanged = FoundationDraftDiffersFromProject(draft);
        if (linked && !await EnsureSignedInAsync())
            return;

        // The corner table is chosen on this page but is not part of the
        // foundation draft, because the draft is what gets sent to the server
        // and this choice never leaves the project file. Writing it here, once
        // every guard above has let the save through, is what actually saves
        // it - the general CollectUiToProject path this page does not use.
        //
        // It counts as a content change so the stamped title blocks are marked
        // for redrawing: changing which block is drawn and leaving the drawn
        // ones alone would show the old table until something else happened to
        // refresh them.
        bool cornerTableChanged = ApplySelectedCornerTable();
        foundationContentChanged |= cornerTableChanged;
        // The ciphers, sheet date and site location do not travel in the Cloud
        // draft either; written here for the same reason as the corner table.
        foundationContentChanged |= ApplySelectedIdentityDetails();
        string baseConcurrencyToken = "";
        if (linked)
        {
            try
            {
                baseConcurrencyToken =
                    ProjectInformationSaveReconciler
                        .RequireCanonicalEditBaseToken(
                            foundationEditBaseConcurrencyToken);
            }
            catch (InvalidOperationException)
            {
                SetStatus(
                    "Энэ засварын сервер суурь хувилбар алга болсон. " +
                    "Болих дараад, Cloud Sync хийж, Засварлахыг дахин нээнэ үү.");
                return;
            }
        }

        foundationSaveInProgress = true;
        RefreshFoundationEditUi();
        bool cloudUpdateQueued = false;
        string cloudSaveNotice = "";
        try
        {
            int foundationVersionBefore = state.Project.Foundation.Version;
            if (linked)
            {
                StudioCloudProjectInformationUpdateRequest request = draft.CreateCloudRequest(
                    state.Project.DesignOrganizationName,
                    state.Project.Cloud.ServerSnapshot.Information.CapacityUnit);
                request.ProjectType = (projectTypeBox.SelectedItem as IStudioProjectTypeDefinition)?.Id
                    ?? state.Project.Identity.ProjectType;
                request.StageType = (projectStageBox.SelectedItem as StudioProjectStageDefinition)?.Id
                    ?? state.Project.Identity.StageCode;
                try
                {
                    StudioCloudProjectDetail updated = await account.UpdateProjectInformationAsync(
                        state.Project.Cloud.ServerProjectId,
                        request,
                        baseConcurrencyToken);
                    ProjectInformationReconciliationResult reconciliation =
                        ProjectInformationSaveReconciler.Compare(
                            request,
                            updated,
                            DateTimeOffset.UtcNow,
                            baseConcurrencyToken);
                    state.Project.Cloud.PendingProjectInformation = reconciliation.PendingUpdate;
                    state.LinkCurrentProjectToCloud(
                        updated,
                        account.Current!.ServerUrl,
                        account.Current.Email,
                        preserveCreation: true,
                        preserveSyncState: true);
                    if (reconciliation.AcceptedByServer && shouldUploadClientLogo)
                    {
                        updated = await account.UploadProjectClientLogoAsync(
                            state.Project.Cloud.ServerProjectId,
                            ResolveClientLogoPath(draft.ClientLogoPath),
                            updated.Project.ConcurrencyToken);
                        state.LinkCurrentProjectToCloud(
                            updated,
                            account.Current!.ServerUrl,
                            account.Current.Email,
                            preserveCreation: true,
                            preserveSyncState: true);
                    }
                    else if (reconciliation.AcceptedByServer && shouldDeleteClientLogo)
                    {
                        updated = await account.DeleteProjectClientLogoAsync(
                            state.Project.Cloud.ServerProjectId,
                            updated.Project.ConcurrencyToken);
                        state.LinkCurrentProjectToCloud(
                            updated,
                            account.Current!.ServerUrl,
                            account.Current.Email,
                            preserveCreation: true,
                            preserveSyncState: true);
                    }
                    if (!reconciliation.AcceptedByServer)
                    {
                        PendingProjectInformationUpdate pending = reconciliation.PendingUpdate!;
                        cloudSaveNotice = BuildCanonicalDifferenceNotice(reconciliation.Differences);
                        ProjectCloudSyncMetadata.MarkConflict(
                            state.Project,
                            pending,
                            state.Project.Cloud.ServerSnapshot.ConcurrencyToken,
                            cloudSaveNotice);
                        cloudUpdateQueued = true;
                    }

                    bool studioMetadataChanged = ApplyStudioFoundationMetadata(draft);
                    if (studioMetadataChanged && state.Project.Foundation.Version <= foundationVersionBefore)
                        state.Project.Foundation.Version = foundationVersionBefore + 1;
                }
                catch (StudioAccountException exception) when (
                    exception.StatusCode is System.Net.HttpStatusCode.NotFound or
                        System.Net.HttpStatusCode.MethodNotAllowed)
                {
                    bool changed = FoundationDraftDiffersFromProject(draft);
                    ApplyCanonicalFoundation(draft);
                    _ = ApplyStudioFoundationMetadata(draft);
                    if (changed && state.Project.Foundation.Version <= foundationVersionBefore)
                        state.Project.Foundation.Version = foundationVersionBefore + 1;
                    state.Project.Cloud.PendingProjectInformation =
                        ProjectInformationSaveReconciler.CreatePendingUpdate(
                            request,
                            DateTimeOffset.UtcNow,
                            baseConcurrencyToken);
                    state.Project.Cloud.SyncStatus = ProjectSyncStatuses.Pending;
                    state.Project.Cloud.LastSyncError = "";
                    state.Project.Cloud.LastSyncNote =
                        "Төслийн мэдээлэл локал mirror-т хадгалагдсан; Cloud ERA server update хүлээгдэж байна.";
                    cloudUpdateQueued = true;
                }
                catch (StudioAccountException exception) when (
                    exception.StatusCode is System.Net.HttpStatusCode.Conflict or
                        System.Net.HttpStatusCode.PreconditionFailed)
                {
                    ApplyCanonicalFoundation(draft);
                    _ = ApplyStudioFoundationMetadata(draft);
                    PendingProjectInformationUpdate pending =
                        ProjectInformationSaveReconciler.CreatePendingUpdate(
                            request,
                            DateTimeOffset.UtcNow,
                            baseConcurrencyToken);
                    state.Project.Cloud.PendingProjectInformation = pending;
                    try
                    {
                        StudioCloudProjectDetail latest = await account.GetProjectAsync(
                            state.Project.Cloud.ServerProjectId);
                        state.LinkCurrentProjectToCloud(
                            latest,
                            account.Current!.ServerUrl,
                            account.Current.Email,
                            preserveCreation: true,
                            preserveSyncState: true);
                    }
                    catch (Exception refreshError) when (
                        refreshError is StudioAccountException or HttpRequestException or TaskCanceledException)
                    {
                        state.Project.Cloud.LastSyncNote =
                            "Conflict илэрсэн боловч server snapshot refresh амжилтгүй: " + refreshError.Message;
                    }

                    string currentToken = state.Project.Cloud.ServerSnapshot.ConcurrencyToken;
                    ProjectCloudSyncMetadata.MarkConflict(
                        state.Project,
                        pending,
                        currentToken,
                        exception.Message);
                    state.SaveProject();
                    foundationEditMode = true;
                    // Never rebase this already-edited draft onto the freshly
                    // downloaded token. The user must explicitly reopen edit
                    // after comparing the canonical server snapshot.
                    foundationEditBaseConcurrencyToken = "";
                    BindFoundationFieldsToUi();
                    RefreshFoundationEditUi();
                    RefreshSyncUi();
                    StudioMessageDialog.Show(
                        Window.GetWindow(Root),
                        BuildProjectInformationConflictMessage(
                            pending,
                            state.Project,
                            state.Project.Cloud.ServerSnapshot),
                        "Төслийн мэдээллийн зөрчил",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    // "Локал засварыг хадгаллаа" said nothing about what was
                    // kept, so it read as a formality next to a page that had
                    // just been refreshed. The count is the reassurance.
                    SetStatus(ProjectInformationConflictReport.Summarize(
                        pending,
                        state.Project,
                        state.Project.Cloud.ServerSnapshot));
                    return;
                }
                catch (Exception exception) when (
                    exception is StudioAccountException or HttpRequestException or TaskCanceledException)
                {
                    bool changed = FoundationDraftDiffersFromProject(draft);
                    ApplyCanonicalFoundation(draft);
                    _ = ApplyStudioFoundationMetadata(draft);
                    if (changed && state.Project.Foundation.Version <= foundationVersionBefore)
                        state.Project.Foundation.Version = foundationVersionBefore + 1;
                    state.Project.Cloud.PendingProjectInformation =
                        ProjectInformationSaveReconciler.CreatePendingUpdate(
                            request,
                            DateTimeOffset.UtcNow,
                            baseConcurrencyToken);
                    ProjectCloudSyncMetadata.MarkError(state.Project, exception.Message);
                    state.Project.Cloud.LastSyncNote =
                        "Төслийн мэдээллийн өөрчлөлт локал mirror-т хадгалагдсан бөгөөд Cloud ERA update хүлээгдэж байна.";
                    cloudUpdateQueued = true;
                    cloudSaveNotice =
                        "Өөрчлөлт локал төсөлд хадгалагдлаа. Cloud ERA шинэчлэлт амжилтгүй: " + exception.Message;
                }
            }
            else
            {
                bool changed = FoundationDraftDiffersFromProject(draft);
                ApplyFoundationDraft(draft);
                if (changed)
                    state.Project.Foundation.Version++;
            }

            if (foundationContentChanged)
            {
                ProjectCloudSyncMetadata.MarkAlbumComponentsPending(
                    state.Project,
                    [
                        ProjectCloudSyncMetadata.CoverComponentCode,
                        ProjectCloudSyncMetadata.CompanyRegistrationComponentCode,
                        ProjectCloudSyncMetadata.CompanyLicenseComponentCode,
                    ]);
                ProjectCloudSyncMetadata.MarkCanonicalTitleBlockPending(state.Project);
            }
            ApplySelectedProjectClassification();
            state.SaveProject();
            foundationEditMode = false;
            foundationEditBaseConcurrencyToken = "";
            pendingClientLogoPath = "";
            clientLogoRemovalPending = false;
            BindProjectToUi();
            if (!linked || !HasCurrentCloudAlbumPreview())
                UpdateAlbum(silent: true, statusPrefix: "Төслийн мэдээлэл шинэчлэгдлээ");
            RefreshProjects();
            RebuildNavigation();
            SelectPage(returnPage);
            if (cornerTableChanged)
            {
                ReportCornerTableChange();
                return;
            }

            SetStatus(!string.IsNullOrWhiteSpace(cloudSaveNotice)
                ? cloudSaveNotice
                : cloudUpdateQueued
                ? "Төслийн мэдээлэл хадгалагдлаа. Cloud ERA server update бэлэн болмогц Sync-ээр илгээгдэнэ."
                : linked
                    ? "Төслийн мэдээлэл Cloud ERA болон локал mirror-т хадгалагдлаа."
                : $"Төслийн мэдээлэл хадгалагдлаа: {state.ProjectPath}");
        }
        catch (Exception exception)
        {
            SetStatus("Төслийн мэдээлэл хадгалахад алдаа: " + exception.Message);
        }
        finally
        {
            foundationSaveInProgress = false;
            RefreshFoundationEditUi();
        }
    }

    private ProjectFoundationEditDraft CaptureFoundationEditDraft()
    {
        string clientType = ProjectClientTypes.Recognize(SelectedClientType);
        string clientLogoPath = state.Project.Foundation.InitiationBasis
            .ClientOrganizationSnapshot.LogoPath;
        string clientLogoOriginalFileName = state.Project.Foundation.InitiationBasis
            .ClientOrganizationSnapshot.LogoOriginalFileName;
        if (!ProjectClientTypes.UsesLogo(clientType) || clientLogoRemovalPending)
        {
            clientLogoPath = "";
            clientLogoOriginalFileName = "";
        }
        else if (!string.IsNullOrWhiteSpace(pendingClientLogoPath))
        {
            clientLogoPath = ProjectDocumentFileStore.StoreInsideProject(
                state.ProjectPath ?? throw new InvalidOperationException("Project path is missing."),
                "client-logo",
                pendingClientLogoPath);
            clientLogoOriginalFileName = Path.GetFileName(pendingClientLogoPath);
        }

        return new ProjectFoundationEditDraft(
            projectNameBox.Text,
            basisSourceBox.Text,
            requestNumberBox.Text,
            clientType,
            clientNameBox.Text,
            clientEmailBox.Text,
            ProjectClientTypes.UsesLogo(clientType) ? clientRepresentativePositionBox.Text : "",
            ProjectClientTypes.UsesLogo(clientType) ? clientRepresentativeNameBox.Text : "",
            clientLogoPath,
            clientLogoOriginalFileName,
            siteAddressBox.Text,
            landReferenceBox.Text,
            basisSourceOrganizationBox.Text,
            basisSummaryBox.Text,
            atdNumberBox.Text,
            atdAuthorityBox.Text,
            atdStatusBox.Text,
            atdSummaryBox.Text,
            atdDocumentDrafts,
            CaptureConceptDesignApprovalDraft(),
            projectCodeBox.Text)
        {
            SectionConsent = CaptureSectionConsentDraft(),
        };
    }

    private bool FoundationDraftDiffersFromProject(ProjectFoundationEditDraft draft)
    {
        ProjectWorkspace project = state.Project;
        ProjectInitiationBasis basis = project.Foundation.InitiationBasis;
        PlanningTaskInformation atd = project.Foundation.PlanningTask;
        return !string.Equals(project.Identity.Code, draft.ProjectCode, StringComparison.Ordinal) ||
            !string.Equals(project.Identity.Name, draft.Name, StringComparison.Ordinal) ||
            !string.Equals(basis.SourceType, draft.BasisSourceType, StringComparison.Ordinal) ||
            !string.Equals(basis.RequestNumber, draft.RequestNumber, StringComparison.Ordinal) ||
            !string.Equals(ProjectClientTypes.Recognize(basis.ClientType), draft.ClientType, StringComparison.Ordinal) ||
            !string.Equals(basis.ClientName, draft.ClientName, StringComparison.Ordinal) ||
            !string.Equals(basis.ClientEmail, draft.ClientEmail, StringComparison.Ordinal) ||
            !string.Equals(basis.ClientRepresentativePosition, draft.ClientRepresentativePosition, StringComparison.Ordinal) ||
            !string.Equals(basis.ClientRepresentativeName, draft.ClientRepresentativeName, StringComparison.Ordinal) ||
            !string.Equals(basis.ClientOrganizationSnapshot.LogoPath, draft.ClientLogoPath, StringComparison.Ordinal) ||
            !string.Equals(basis.ClientOrganizationSnapshot.LogoOriginalFileName, draft.ClientLogoOriginalFileName, StringComparison.Ordinal) ||
            !string.Equals(basis.SiteAddress, draft.SiteAddress, StringComparison.Ordinal) ||
            !string.Equals(basis.LandReference, draft.LandReference, StringComparison.Ordinal) ||
            !string.Equals(basis.SourceOrganizationName, draft.SourceOrganizationName, StringComparison.Ordinal) ||
            !string.Equals(basis.Summary, draft.BasisSummary, StringComparison.Ordinal) ||
            !string.Equals(atd.AtdNumber, draft.AtdNumber, StringComparison.Ordinal) ||
            !string.Equals(atd.IssuingAuthorityName, draft.AtdAuthorityName, StringComparison.Ordinal) ||
            !string.Equals(atd.Status, draft.AtdStatus, StringComparison.Ordinal) ||
            !string.Equals(atd.Summary, draft.AtdSummary, StringComparison.Ordinal) ||
            AtdDocumentDraftsDifferFromProject(draft.AtdDocuments) ||
            ConceptApprovalDiffers(project.Foundation.ApprovalWorkflow, draft.ConceptDesignApproval) ||
            WorkingDrawingSectionConsentList.Differs(
                project.Foundation.ApprovalWorkflow.WorkingDrawingSectionConsent,
                draft.SectionConsent);
    }

    private bool ApplyStudioFoundationMetadata(ProjectFoundationEditDraft draft)
    {
        ProjectInitiationBasis basis = state.Project.Foundation.InitiationBasis;
        PlanningTaskInformation atd = state.Project.Foundation.PlanningTask;
        bool changed =
            !string.Equals(basis.SourceType, draft.BasisSourceType, StringComparison.Ordinal) ||
            !string.Equals(basis.RequestNumber, draft.RequestNumber, StringComparison.Ordinal) ||
            !string.Equals(ProjectClientTypes.Recognize(basis.ClientType), draft.ClientType, StringComparison.Ordinal) ||
            !string.Equals(basis.ClientEmail, draft.ClientEmail, StringComparison.Ordinal) ||
            !string.Equals(basis.ClientRepresentativePosition, draft.ClientRepresentativePosition, StringComparison.Ordinal) ||
            !string.Equals(basis.ClientRepresentativeName, draft.ClientRepresentativeName, StringComparison.Ordinal) ||
            !string.Equals(basis.ClientOrganizationSnapshot.LogoPath, draft.ClientLogoPath, StringComparison.Ordinal) ||
            !string.Equals(basis.ClientOrganizationSnapshot.LogoOriginalFileName, draft.ClientLogoOriginalFileName, StringComparison.Ordinal) ||
            !string.Equals(basis.SourceOrganizationName, draft.SourceOrganizationName, StringComparison.Ordinal) ||
            !string.Equals(atd.AtdNumber, draft.AtdNumber, StringComparison.Ordinal) ||
            !string.Equals(atd.Status, draft.AtdStatus, StringComparison.Ordinal) ||
            !string.Equals(atd.Summary, draft.AtdSummary, StringComparison.Ordinal) ||
            AtdDocumentDraftsDifferFromProject(draft.AtdDocuments) ||
            ConceptApprovalDiffers(state.Project.Foundation.ApprovalWorkflow, draft.ConceptDesignApproval) ||
            WorkingDrawingSectionConsentList.Differs(
                state.Project.Foundation.ApprovalWorkflow.WorkingDrawingSectionConsent,
                draft.SectionConsent);

        basis.SourceType = draft.BasisSourceType;
        basis.RequestNumber = draft.RequestNumber;
        basis.ClientType = draft.ClientType;
        basis.ClientEmail = draft.ClientEmail;
        basis.ClientRepresentativePosition = draft.ClientRepresentativePosition;
        basis.ClientRepresentativeName = draft.ClientRepresentativeName;
        basis.SourceOrganizationName = draft.SourceOrganizationName;
        basis.ClientOrganizationSnapshot.Name = draft.ClientName;
        basis.ClientOrganizationSnapshot.DisplayName = draft.ClientName;
        basis.ClientOrganizationSnapshot.OrganizationType = draft.ClientType switch
        {
            ProjectClientTypes.GovernmentAuthority => "GovernmentAuthority",
            ProjectClientTypes.Organization => "ClientOrganization",
            _ => "Citizen",
        };
        basis.ClientOrganizationSnapshot.LogoPath = draft.ClientLogoPath;
        basis.ClientOrganizationSnapshot.LogoOriginalFileName = draft.ClientLogoOriginalFileName;
        atd.AtdNumber = draft.AtdNumber;
        atd.Status = draft.AtdStatus;
        atd.Summary = draft.AtdSummary;
        ApplyAtdDocumentDrafts(draft.AtdDocuments);
        ApplyConceptApprovalDraft(draft.ConceptDesignApproval);
        ApplySectionConsentDraft(draft.SectionConsent);
        return changed;
    }

    private void ApplyCanonicalFoundation(ProjectFoundationEditDraft draft)
    {
        ProjectInitiationBasis basis = state.Project.Foundation.InitiationBasis;
        state.Project.Identity.Code = draft.ProjectCode;
        state.Project.Identity.Name = draft.Name;
        state.Project.Identity.Description = draft.BasisSummary.Trim();
        basis.ClientName = draft.ClientName;
        basis.SiteAddress = draft.SiteAddress;
        basis.Summary = draft.BasisSummary;
        state.Project.Foundation.PlanningTask.IssuingAuthorityName = draft.AtdAuthorityName;
    }

    private void ApplyFoundationDraft(ProjectFoundationEditDraft draft)
    {
        ApplyCanonicalFoundation(draft);
        state.Project.Foundation.InitiationBasis.LandReference = draft.LandReference;
        _ = ApplyStudioFoundationMetadata(draft);
    }

    private static StudioCloudProjectInformationUpdateRequest ToCloudProjectInformationRequest(
        PendingProjectInformationUpdate pending) => ProjectInformationSaveReconciler.CreateRequest(pending);

    private static string BuildCanonicalDifferenceNotice(IReadOnlyList<string> differences)
    {
        string[] labels = differences.Select(field => field switch
        {
            "Name" => "төслийн нэр",
            "ClientName" => "захиалагч",
            "PlanningAuthorityName" => "АТД олгосон байгууллага",
            "DesignOrganizationName" => "зураг төслийн байгууллага",
            "Location" => "төслийн хаяг",
            "BuildingPurpose" => "товч мэдээлэл",
            "CapacityUnit" => "хүчин чадлын нэгж",
            _ => field,
        }).ToArray();

        // This used to blame "Cloud ERA permission and source rules", which is
        // both wrong and expensive: the server takes these edits from anyone
        // holding ProjectAdmin, and the real reasons are that a few fields are
        // not carried at all and that the project's version moved on. Naming
        // permissions sent the user looking for a rights problem that was never
        // there, and left them believing the software denied their colleagues.
        return "Дараах мэдээллийг Cloud ERA хүлээж аваагүй: " +
            $"{string.Join(", ", labels)}. " +
            "Таны бичсэн утга төсөлдөө хадгалагдсан хэвээр байгаа бөгөөд дараагийн " +
            "синк дээр дахин илгээгдэнэ. Энэ нь эрхийн асуудал биш.";
    }

    private void SaveProject()
    {
        if (!state.HasOpenProject)
        {
            return;
        }
        try
        {
            CollectUiToProject();
            state.SaveProject();
            RefreshProjects();
            RebuildNavigation();
            SelectPage(activePage);
            SetStatus($"Хадгалагдлаа: {state.ProjectPath}");
        }
        catch (Exception exception)
        {
            SetStatus($"Хадгалахад алдаа: {exception.Message}");
        }
    }

    private bool UpdateAlbum(
        bool silent,
        string? statusPrefix = null,
        StudioWorkspaceOperation origin = StudioWorkspaceOperation.ExplicitAlbumEdit)
    {
        lastAlbumUpdateException = null;

        // A fresh look each pass: the owner may have saved a render since the last
        // one, and a memo that outlived its pass would answer for the old disk.
        linkedSourceSurveyThisPass = null;
        if (!state.HasOpenProject)
        {
            return false;
        }
        if (!CanEditProjectContent())
        {
            if (!silent)
                SetStatus("Таны project role альбум боловсруулах эрхгүй байна.");
            return false;
        }
        // A moved format redraws Studio's own pages even when no source moved.
        bool formatMoved = state.MarkGeneratedPagesIfFormatChanged();
        if (!formatMoved && !AlbumMustBeDrawn(origin))
        {
            // Nothing the album is drawn from has moved since the file on disk was
            // made, so there is nothing to draw. This is the whole of the owner's
            // rule: «нэгэнт үүсчихсэн бүх өөрчлөлтүүдээ хүлээгээд авчихсан төсөл
            // дахин дахин үүсээд байх ямар хэрэг байна вэ?»
            return true;
        }

        try
        {
            bool collectUi = StudioRefreshSyncOperationPolicy.ShouldCollectProjectUi(origin);
            // 🔴 THE DECISION IS HALF THE FIX; THIS IS THE OTHER HALF. Only
            // ExplicitAlbumEdit reconciles by origin, so a sync or a source refresh
            // draws from the copy the project already holds. Deciding «the render
            // moved» and then drawing the OLD one would be worse than today: the
            // album would report a rebuild that changed nothing, and we would
            // believe it was fixed.
            bool reconcileLinkedProjectAssets =
                StudioRefreshSyncOperationPolicy.ShouldReconcileLinkedProjectAssets(
                    origin) ||
                LinkedVisualizationSourcesHaveMoved();
            AlbumBuildResult result;
            AlbumBuildResult cloudUnion = null!;
            bool cloudUnionBuilt = false;
            // Pages drawn by an older build cannot be refreshed by composing the
            // canonical album - that is where they live. When the album is
            // behind the current renderer, this device draws its own components
            // again and takes the local build path instead.
            bool renderedByAnOlderBuild = AlbumWasRenderedByAnOlderBuild();
            if (renderedByAnOlderBuild)
                MarkOwnAlbumComponentsForRerender();

            if (!renderedByAnOlderBuild &&
                StudioRefreshSyncOperationPolicy.ShouldAttemptCloudUnionPreview(origin))
            {
                try
                {
                    cloudUnionBuilt = TryBuildCloudUnionAlbumPreview(
                        out cloudUnion,
                        collectUi);
                }
                catch (Exception exception) when (
                    StudioRefreshSyncOperationPolicy.ShouldFallbackToLocalAlbumBuild(
                        origin,
                        exception))
                {
                    // A stale or partially migrated canonical preview must not block
                    // generation of the current device's valid working-drawing album.
                    cloudUnionBuilt = false;
                }
            }

            if (cloudUnionBuilt)
            {
                result = cloudUnion;
            }
            else
            {
                bool cloudLinked =
                    state.Project.Cloud.Origin.Equals(
                        ProjectOrigins.Cloud,
                        StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(
                        state.Project.Cloud.ServerProjectId);
                int cloudOnlySourceComponentCount =
                    StudioCloudAlbumLocalityPolicy
                        .CloudOnlySourceComponentCount(
                            state.Project,
                            account.Current?.Email,
                            StudioDeviceIdentity.Fingerprint);
                if (StudioRefreshSyncOperationPolicy
                    .ShouldDeferLocalAlbumReplacement(
                        origin,
                        cloudLinked,
                        cloudUnionBuilt,
                        cloudOnlySourceComponentCount))
                {
                    if (TryDeferSourceRefreshWithoutCanonicalUnion(
                            cloudOnlySourceComponentCount,
                            statusPrefix,
                            out Exception? validationFailure))
                    {
                        return true;
                    }

                    throw validationFailure ??
                        new InvalidDataException(
                            "Local source contribution validation failed.");
                }

                if (origin == StudioWorkspaceOperation.LocalPdfPageEdit)
                {
                    StudioPdfPageEditAlbumRouteDecision route =
                        StudioPdfPageEditCloudPolicy.ResolveAlbumRoute(
                            state.Project,
                            account.Current?.Email,
                            StudioDeviceIdentity.Fingerprint);
                    if (route.Route ==
                        StudioPdfPageEditAlbumRoute.CanonicalPatchOrDefer)
                    {
                        if (TryDeferLocalPdfPageEditWithoutCanonical(
                                route,
                                statusPrefix,
                                out Exception? validationFailure))
                        {
                            return true;
                        }

                        throw validationFailure ??
                            new InvalidDataException(
                                "Local PDF page edit validation failed.");
                    }
                }

                result = BuildLatestAlbum(
                    collectUi,
                    reconcileLinkedProjectAssets);
            }
            // The review (магадлал) is the working-drawing stage's, read from the
            // project's stage - a concept or ХЕТ album shows none and logs none.
            bool reviewed = AlbumReviewChecklist.AppliesTo(
                state.Project.Identity.ProjectType,
                state.Project.Identity.StageCode);
            if (!reviewed)
                result.Warnings.RemoveAll(warning =>
                    (warning ?? "").StartsWith(AlbumReviewChecklist.Prefix, StringComparison.Ordinal));
            lastAlbumBuildWarnings = result.Warnings.ToList();
            if (reviewed)
                RecordAlbumReview(result.Warnings);
            // A count leaves somebody to find which sheet across thirty-odd
            // pages, so the first one is named and the rest counted.
            var warningSuffix = result.Warnings.Count switch
            {
                0 => "",
                1 => $" — анхааруулга: {result.Warnings[0]}",
                _ => $" — {result.Warnings.Count} анхааруулга, эхнийх нь: {result.Warnings[0]}",
            };
            var updateMessage = $"Альбум шинэчлэгдлээ: {result.SheetCount} sheet, {result.PageCount} хуудас - {result.OutputPath}{warningSuffix}";
            SetStatus(string.IsNullOrWhiteSpace(statusPrefix)
                ? updateMessage
                : $"{statusPrefix}. {updateMessage}");
            return true;
        }
        catch (Exception exception)
        {
            lastAlbumUpdateException = exception;
            Exception visibleException = exception;
            if (origin is
                    StudioWorkspaceOperation.SourceRefresh or
                    StudioWorkspaceOperation.LocalPdfPageEdit &&
                exception is AlbumBuildException buildException)
            {
                if (TryDeferSourceRefreshAlbumBuild(
                        origin,
                        buildException,
                        statusPrefix,
                        out Exception? localValidationFailure))
                {
                    return true;
                }

                if (localValidationFailure is not null)
                    visibleException = localValidationFailure;
            }
            if (!silent)
            {
                SetStatus($"Альбум шинэчлэхэд алдаа: {visibleException.Message}");
            }
            return false;
        }
    }

    /// <summary>
    /// Whether the album has to be drawn, or the one on disk still stands.
    ///
    /// 🔴 THE ANSWER USED TO BE «ALWAYS», AND IT COST THE PRODUCT ITS USABILITY.
    /// The owner measured it on their own machine: ten minutes and 9.7 GB to
    /// reproduce a file that already existed. Their rule is two triggers and
    /// nothing else - a package arriving from a plugin, and a sync - with the
    /// finished album standing between them, across restarts.
    /// </summary>
    private bool AlbumMustBeDrawn(StudioWorkspaceOperation origin)
    {
        AlbumRebuildDecision decision = DecideWhetherToDrawAlbum(origin);

        // 🔴 EVERY PATH IS RECORDED, INCLUDING - ESPECIALLY - THE SKIP. A build
        // leaves a file behind; a build correctly skipped leaves nothing, and
        // until this line the only way to tell «it did not rebuild» from «it
        // rebuilt quickly» was how long it felt. Recorded at the ONE exit so a
        // branch added later cannot quietly escape being written down.
        state.Project.PrimaryAlbum.LastDraw ??= new AlbumDrawRecord();
        state.Project.PrimaryAlbum.LastDraw.Record(
            decision.MustDraw,
            decision.Reason.ToString(),
            DateTimeOffset.UtcNow);

        return decision.MustDraw;
    }


    /// <summary>
    /// Whether a linked render has been overwritten since the project copied it -
    /// asked ONCE per album pass.
    ///
    /// 🔴 ONE ANSWER, BECAUSE TWO CALLERS ACT ON IT. The rebuild decision uses it
    /// to say «draw», and the build uses it to say «reconcile». Surveying the disk
    /// twice would let a file land between the two reads: the album would be drawn
    /// for a reason the build then declined to act on, and the result would be a
    /// rebuild that changed nothing while reporting that it had. The memo is
    /// cleared at the start of each pass, so a second update in the same session
    /// looks again.
    /// </summary>
    private bool LinkedVisualizationSourcesHaveMoved()
    {
        linkedSourceSurveyThisPass ??= state.SurveyLinkedVisualizationSources();
        return linkedSourceSurveyThisPass.AnyMoved;
    }

    /// <summary>
    /// The survey taken during the album pass in progress, or null before one has
    /// been taken. Not a cache across passes - a memo within one.
    /// </summary>
    private LinkedSourceSurvey? linkedSourceSurveyThisPass;

    private AlbumRebuildDecision DecideWhetherToDrawAlbum(StudioWorkspaceOperation origin)
    {
        if (StudioAlbumRebuildPolicy.AlwaysDraws(origin))
            return new AlbumRebuildDecision(true, AlbumRebuildReason.OriginAlwaysDraws);

        // 🔴 ASKED BEFORE THE FINGERPRINT, BECAUSE THE FINGERPRINT CANNOT SEE IT.
        // A render overwritten at its source leaves the project record untouched -
        // the stored sha256 is still the old one - so the fingerprint does not
        // move and «nothing changed» is the wrong answer. Reads only.
        if (LinkedVisualizationSourcesHaveMoved())
            return new AlbumRebuildDecision(true, AlbumRebuildReason.LinkedSourceMoved);

        string fingerprint = "";
        try
        {
            // Asked WITHOUT reconciling linked assets: reconciliation writes to
            // the project, and a question about whether to do work must not
            // itself be the work. The two triggers above reconcile on their own
            // path, which is where that belongs.
            fingerprint = AlbumBuildFingerprint.Of(
                state.CreateAlbumBuildProject(reconcileLinkedProjectAssets: false));
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or
                InvalidDataException or InvalidOperationException or NotSupportedException)
        {
            // Unknown is not «nothing changed». Draw.
            return new AlbumRebuildDecision(true, AlbumRebuildReason.FingerprintUnreadable);
        }

        return StudioAlbumRebuildPolicy.Decide(
            origin,
            fingerprint,
            state.Project.PrimaryAlbum.LastBuildFingerprint,
            CurrentBuiltAlbumIsPresent());
    }

    /// <summary>
    /// Whether the PDF the album record points at is still on disk. A record
    /// naming a file somebody deleted is not an album, and reading it as one
    /// leaves a person with nothing on screen and no way to refill it.
    /// </summary>
    private bool CurrentBuiltAlbumIsPresent()
    {
        string? path = ResolveCurrentProjectAlbumPath();
        return !string.IsNullOrWhiteSpace(path) && File.Exists(path);
    }

    private AlbumBuildResult BuildLatestAlbum(
        bool collectUi = true,
        bool reconcileLinkedProjectAssets = true)
    {
        if (collectUi)
            CollectUiToProject();
        string outputFolder = state.ResolveOutputFolder();
        Directory.CreateDirectory(outputFolder);
        if (BuildingWorkingDrawingAlbumTemplate.Supports(
                state.Project.Identity.ProjectType,
                state.Project.Identity.StageCode))
        {
            return BuildWorkingDrawingAlbums(outputFolder, reconcileLinkedProjectAssets);
        }
        string outputPath = Path.Combine(outputFolder, $"{SafeFileName(state.Album.Title)}.pdf");
        // Taken from the SAME instance that is about to be drawn. Computing it
        // again afterwards would fingerprint a project that had moved on during
        // the build, and the album would be declared current when it was not.
        AlbumProject buildInput = state.CreateAlbumBuildProject(reconcileLinkedProjectAssets);
        string fingerprint = AlbumBuildFingerprint.Of(buildInput);

        // 🔴 THE NUMBER THAT ANSWERS «THIS WAS SLOW». Measured here rather than
        // inferred from when somebody noticed: the owner's report arrives hours
        // later, and by then the only alternative evidence is a file timestamp
        // that says when a build ENDED, not how long it ran.
        long startedTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        AlbumBuildResult result = state.Builder.Build(
            buildInput,
            state.Library,
            outputPath);
        // The album shown here carries the signed-in person's signature beside
        // their own name; the pages Studio uploads are built elsewhere.
        StampHolderSignatureInPlace(result.OutputPath);
        double drewSeconds =
            (double)(System.Diagnostics.Stopwatch.GetTimestamp() - startedTicks) /
            System.Diagnostics.Stopwatch.Frequency;
        lastAlbumPath = result.OutputPath;
        state.RecordBuiltAlbum(
            result.OutputPath,
            result.PageCount,
            "Studio generated album",
            account.Current?.Email ?? Environment.UserName);
        // Written only after the build succeeded. A fingerprint stored beside a
        // file that was never produced would silence every later build.
        state.Project.PrimaryAlbum.LastBuildFingerprint = fingerprint;
        state.Project.PrimaryAlbum.LastDraw ??= new AlbumDrawRecord();
        state.Project.PrimaryAlbum.LastDraw.RecordDrawFinished(
            DateTimeOffset.UtcNow,
            drewSeconds);
        state.SaveProject();
        if (activePage == StudioPage.Albums)
            RefreshAlbumWorkspace(selectItemKey: selectedAlbumWorkspaceKey);
        RefreshSyncUi();
        return result;
    }

    private AlbumBuildResult BuildWorkingDrawingAlbums(
        string outputFolder,
        bool reconcileLinkedProjectAssets)
    {
        BuildingWorkingDrawingAlbumCatalog.EnsureAlbums(state.Project);
        AlbumProject project = state.CreateAlbumBuildProject(reconcileLinkedProjectAssets);
        List<AlbumPageDefinition> allPages = project.Album.Pages.ToList();
        AlbumBuildResult? primaryResult = null;
        foreach (ProjectAlbumRecord album in state.Project.Deliverables.Albums.ToList())
        {
            string buildingGroupId =
                BuildingWorkingDrawingAlbumCatalog.BuildingGroupIdOf(album.Id);
            // Within a building the sheets run set by set - ЕХ, then БА, ББ and
            // the rest - while the album's own order decides inside a set.
            List<AlbumPageDefinition> pages = allPages
                .Where(page => PageBelongsToBuildingAlbum(page, buildingGroupId, album.IsPrimary))
                .OrderBy(page => BuildingWorkingDrawingAlbumCatalog.SectionOrder(WorkingDrawingMarkOf(page)))
                .ToList();

            // Do not publish an empty building album before its sheets arrive.
            // The record still exists in Studio and becomes live automatically
            // as soon as a package lands on that building.
            if (pages.Count == 0 && !album.IsPrimary)
                continue;

            project.Album.Pages = pages;
            project.Album.Title = album.Title;
            string outputPath = Path.Combine(outputFolder, $"{SafeFileName(album.Title)}.pdf");
            AlbumBuildResult result = state.Builder.Build(project, state.Library, outputPath);
            StampHolderSignatureInPlace(result.OutputPath);
            album.LastPdfPath = Path.GetRelativePath(state.ResolveProjectFolder(), result.OutputPath);
            album.LastPageCount = result.PageCount;
            album.LastPageSizeSummary = "Studio generated working drawing album";
            album.LastPdfSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(result.OutputPath))).ToLowerInvariant();
            album.RendererRevision = StudioAlbumRendererMigration.CurrentRevision;
            if (album.IsPrimary)
            {
                primaryResult = result;
                lastAlbumPath = result.OutputPath;
                state.RecordBuiltAlbum(result.OutputPath, result.PageCount, "Studio generated working drawing album", account.Current?.Email ?? Environment.UserName);
            }
        }
        project.Album.Pages = allPages;
        state.SaveProject();
        if (activePage == StudioPage.Albums)
            RefreshAlbumWorkspace(selectItemKey: selectedAlbumWorkspaceKey);
        RefreshSyncUi();
        ReportSheetsOutsideEveryBuilding(allPages);
        return primaryResult ?? throw new InvalidDataException("Ажлын зургийн альбом үүсгэх хуудас олдсонгүй.");
    }

    /// <summary>
    /// Studio's own generated pages - the cover, the drawing list, the
    /// explanatory note - are the general part of every volume, so each
    /// building's album carries its own copy. A sheet no one has filed under a
    /// building stays with the first album rather than being dropped.
    /// </summary>
    /// <summary>
    /// Says how many sheets went into the first album because no building
    /// claimed them.
    ///
    /// The sheets are not lost, so nothing looked wrong; they simply are not
    /// in the building they were drawn for. Said at the end of a build,
    /// because that is the moment the album is about to leave the office.
    /// </summary>
    private void ReportSheetsOutsideEveryBuilding(IEnumerable<AlbumPageDefinition> pages)
    {
        int unassigned = ProjectBuildingComposition.CountUnassignedSheets(
            state.Project.BuildingGroups,
            state.Project.SheetBuildingAssignments,
            pages.Select(page => page.SheetKey));
        if (unassigned == 0)
            return;

        SetStatus(
            $"{unassigned} хуудас ямар ч барилгад оноогдоогүй тул эхний альбомд орлоо. " +
            "«Барилга тохируулах» цонхоор оноогоод дахин үүсгэнэ үү.");
    }

    private bool PageBelongsToBuildingAlbum(
        AlbumPageDefinition page,
        string buildingGroupId,
        bool isPrimaryAlbum)
    {
        string sheetKey = (page.SheetKey ?? "").Trim();
        if (sheetKey.Length == 0)
            return true;

        if (!state.Project.SheetBuildingAssignments.TryGetValue(sheetKey, out string? assigned) ||
            string.IsNullOrWhiteSpace(assigned))
        {
            return isPrimaryAlbum;
        }

        return string.IsNullOrWhiteSpace(buildingGroupId)
            ? isPrimaryAlbum
            : assigned.Trim().Equals(buildingGroupId, StringComparison.OrdinalIgnoreCase);
    }

    private string WorkingDrawingMarkOf(AlbumPageDefinition page)
    {
        SheetRecord? source = state.Library.Find(page.SheetKey);
        return source?.Entry.Discipline ??
               source?.Entry.Number?.Split('-').FirstOrDefault() ??
               "";
    }

    private async Task SynchronizeCurrentProjectAsync()
    {
        string operationId = BeginDiagnosticOperation(
            "cloud_sync",
            "cloud_sync_started",
            "Cloud Sync үйлдэл эхэллээ.");
        if (!StudioRefreshSyncOperationPolicy.CanStartCloudSync(
                state.HasOpenProject,
                refreshingCurrentProjectAccess,
                sourceRefreshInProgress,
                syncInProgress || syncPreparationInProgress))
        {
            string reasonCode;
            string message;
            if (!state.HasOpenProject)
            {
                reasonCode = "cloud_sync_no_open_project";
                message = "Cloud Sync зогслоо: нээлттэй төсөл алга.";
            }
            else if (sourceRefreshInProgress)
            {
                reasonCode = "cloud_sync_blocked_by_source_refresh";
                message = "Cloud Sync зогслоо: Source Refresh дууссаны дараа дахин ажиллуулна уу.";
            }
            else if (refreshingCurrentProjectAccess)
            {
                reasonCode = "cloud_sync_access_refresh_running";
                message = "Cloud Sync зогслоо: төслийн access шалгалт дуусаагүй байна.";
            }
            else
            {
                reasonCode = "cloud_sync_already_running";
                message = "Cloud Sync аль хэдийн ажиллаж байна.";
            }
            SetOperationStatus(
                operationId,
                "cloud_sync",
                "blocked",
                reasonCode,
                message);
            return;
        }
        if (!await EnsureSignedInAsync())
        {
            SetOperationStatus(
                operationId,
                "cloud_sync",
                "blocked",
                "cloud_sync_sign_in_required",
                "Cloud Sync зогслоо: Studio бүртгэлээр нэвтрээгүй.");
            return;
        }
        if (sourceRefreshInProgress)
        {
            SetOperationStatus(
                operationId,
                "cloud_sync",
                "blocked",
                "cloud_sync_blocked_by_source_refresh",
                "Cloud Sync зогслоо: Source Refresh дууссаны дараа дахин ажиллуулна уу.");
            return;
        }

        string projectId = state.Project.Cloud.ServerProjectId;
        if (string.IsNullOrWhiteSpace(projectId))
        {
            SetOperationStatus(
                operationId,
                "cloud_sync",
                "blocked",
                "cloud_sync_project_not_linked",
                "Энэ локал төсөл Cloud ERA project-той холбогдоогүй байна.");
            return;
        }

        StudioOperationContext operationContext = CaptureOperationContext();
        string sourceRescanProjectId = state.Project.ProjectId;
        string? sourceRescanProjectPath = state.ProjectPath;
        bool resumeSourceIntakeAfterSync = false;
        long sourceSnapshotVersion = -1;
        syncPreparationInProgress = true;
        RefreshSyncUi();
        try
        {
            RequireOperationContext(operationContext, "cloud_sync_prepare");
            MarkCompanyPagesWhoseCopiesArrived();
            state.SaveProject();
            int retiredSourceCount =
                await ProcessPendingDesignSourceRemovalsAsync(
                    projectId,
                    operationContext);
            RequireOperationContext(operationContext, "cloud_sync_source_retire");
            if (retiredSourceCount > 0)
            {
                RecordDiagnosticOperation(
                    operationId,
                    "cloud_sync",
                    "progress",
                    "cloud_sync_source_retire_confirmed",
                    $"{retiredSourceCount} source registry row retire баталгаажиж, локал mirror альбумын tombstone-д бэлэн боллоо.");
            }

            using IDisposable intakeSuspension =
                state.Intake.SuspendProcessing();
            resumeSourceIntakeAfterSync = true;
            await dispatcher.InvokeAsync(
                static () => { },
                DispatcherPriority.ContextIdle);
            RequireOperationContext(operationContext, "cloud_sync_source_snapshot");
            FlushDeferredPackageResults();
            sourceSnapshotVersion =
                StudioSourceSyncSnapshotGuard.Capture(state.Library);

            SetOperationStatus(
                operationId,
                "cloud_sync",
                "progress",
                "cloud_sync_inspecting_changes",
                "Энэ Studio болон Cloud ERA-ийн өөрчлөлтийг харьцуулж байна...");
            StudioCloudProjectRefreshResult remote =
                await InspectCurrentProjectCloudChangesAsync(projectId);
            RequireOperationContext(operationContext, "cloud_sync_inspection");
            StudioSourceSyncSnapshotGuard.Require(
                state.Library,
                sourceSnapshotVersion,
                "cloud_sync_inspection");
            if (remote.Project is not null)
            {
                StudioCanonicalAlbumRebuildResolution rebuild =
                    StudioCanonicalAlbumRebuildPolicy.Apply(
                        state.Project,
                        remote.Project);
                // Persist the server fact before the preview dialog. A user may
                // cancel the upload, but a stale cached PDF must remain
                // non-canonical after Studio restarts.
                state.SaveProject();
                if (rebuild.IsPending)
                {
                    bool hasVerifiedCachedRevision =
                        TryGetCachedCanonicalAlbum(
                            out _,
                            out _);
                    StudioCanonicalAlbumPreviewDecision previewDecision =
                        StudioCanonicalAlbumPreviewPolicy.Resolve(
                            rebuild,
                            hasVerifiedCachedRevision);
                    if (!previewDecision.CanDisplay)
                        ClearCloudAlbumPreviewCache();
                    RecordDiagnosticOperation(
                        operationId,
                        "cloud_sync",
                        previewDecision.CanDisplay
                            ? "deferred"
                            : "progress",
                        previewDecision.CanDisplay
                            ? "cloud_album_rebuild_pending_preview_available"
                            : StudioCanonicalAlbumRebuildPolicy
                                .DiagnosticReasonCode,
                        StudioCanonicalAlbumRebuildPolicy.Describe(rebuild) +
                        (previewDecision.CanDisplay
                            ? " Latest verified Cloud revision remains visible if the upload is cancelled."
                            : " No verified cached revision is available; the stale preview was removed."));
                }
            }

            string fingerprint = StudioDeviceIdentity.Fingerprint;
            string shortFingerprint = fingerprint[..Math.Min(8, fingerprint.Length)];
            CloudSyncPreviewPlan plan = CloudSyncPreviewPlanner.Build(
                state.Project,
                account.Current?.Email,
                $"{Environment.MachineName} · {shortFingerprint}",
                remote,
                fingerprint,
                hasVerifiedDocumentPayload: document =>
                    state.ProjectPath is not null &&
                    StudioAuxiliarySourceLocalityPolicy.HasVerifiedPayload(
                        state.ProjectPath,
                        document),
                hasVerifiedVisualizationPayload: image =>
                    state.ProjectPath is not null &&
                    StudioAuxiliarySourceLocalityPolicy.HasVerifiedPayload(
                        state.ProjectPath,
                        image));
            // What the plan refuses is read-only here before anyone approves it, so
            // a run that stops at the preview still counts it as blocked, not failed.
            IReadOnlyList<string> pendingAtPreview =
                ProjectCloudSyncMetadata.PendingAlbumComponents(state.Project);
            RememberSyncRefusedComponents(
                pendingAtPreview,
                pendingAtPreview
                    .Except(plan.Blocked.Select(item => item.Code), StringComparer.OrdinalIgnoreCase)
                    .ToList());
            // The bridge decides here instead of a person (docs/STU-BRIDGE.md);
            // the plan is the same one the dialog would have shown.
            bool approved;
            if (bridgeSyncDecision is bool bridgeDecision)
            {
                lastBridgeSyncPlan = plan;
                approved = bridgeDecision;
            }
            else
            {
                var dialog = new CloudSyncPreviewDialog(plan)
                {
                    Owner = Window.GetWindow(Root),
                };
                approved = dialog.ShowDialog() == true;
            }
            if (!approved)
            {
                SetOperationStatus(
                    operationId,
                    "cloud_sync",
                    "cancelled",
                    "cloud_sync_cancelled_by_user",
                    "Cloud ERA Sync цуцлагдлаа. Локал pending өөрчлөлт хадгалагдсан.");
                return;
            }
            RequireOperationContext(operationContext, "cloud_sync_preview");
            StudioSourceSyncSnapshotGuard.Require(
                state.Library,
                sourceSnapshotVersion,
                "cloud_sync_preview");

            if (remote.IsModified)
            {
                bool refreshed = await RefreshCurrentProjectCloudAccessAsync(
                    reportResult: true,
                    inspectedRefresh: remote);
                RequireOperationContext(operationContext, "cloud_sync_remote_refresh");
                StudioSourceSyncSnapshotGuard.Require(
                    state.Library,
                    sourceSnapshotVersion,
                    "cloud_sync_remote_refresh");
                if (!refreshed)
                {
                    SetOperationStatus(
                        operationId,
                        "cloud_sync",
                        "error",
                        "cloud_sync_remote_refresh_failed",
                        "Cloud Sync зогслоо: canonical Cloud snapshot татагдаагүй.");
                    return;
                }
            }
            else
            {
                ProjectCloudSyncMetadata.MarkCloudChecked(
                    state.Project,
                    DateTimeOffset.UtcNow);
                state.SaveProject();
            }

            RecordBlockedSyncNote(plan);
            if (!plan.HasUploads)
            {
                SetOperationStatus(
                    operationId,
                    "cloud_sync",
                    plan.HasBlockedPendingChanges ? "blocked" : "completed",
                    plan.HasBlockedPendingChanges
                        ? "cloud_sync_locality_or_authority_blocked"
                        : "cloud_sync_no_changes",
                    plan.HasBlockedPendingChanges
                        ? "Cloud өөрчлөлт татагдлаа. Upload эрх эсвэл яг энэ бүртгэл/төхөөрөмжийн баталгаатай локал binding/payload байхгүй өөрчлөлтүүд илгээгдээгүй, pending хэвээр үлдлээ."
                        : "Cloud ERA Sync шалгалт дууслаа. Илгээх эсвэл татах өөрчлөлт алга.");
                return;
            }

            await SyncCurrentProjectAsync(
                plan,
                operationId,
                operationContext,
                sourceSnapshotVersion);
            // The upload writes its own note; what it could not send is added
            // after, so the reason outlives this session.
            RecordBlockedSyncNote(plan);
            RequireOperationContext(operationContext, "cloud_sync_complete");
            StudioSourceSyncSnapshotGuard.Require(
                state.Library,
                sourceSnapshotVersion,
                "cloud_sync_complete");
        }
        catch (StudioOperationContextChangedException exception)
        {
            SetOperationStatus(
                operationId,
                "cloud_sync",
                "cancelled",
                "cloud_sync_account_or_project_context_changed",
                "Cloud Sync цуцлагдлаа: ажиллаж байх үед бүртгэл эсвэл нээлттэй төсөл өөрчлөгдсөн. Хуучин үр дүн шинэ төлөвт бичигдээгүй.",
                exception);
        }
        catch (StudioSourceSyncSnapshotChangedException exception)
        {
            SetOperationStatus(
                operationId,
                "cloud_sync",
                "cancelled",
                "cloud_sync_source_snapshot_changed",
                "Cloud Sync цуцлагдлаа: preview хийснээс хойш локал source package өөрчлөгдсөн. Шинэ snapshot-оор Sync-ийг дахин ажиллуулна уу.",
                exception);
        }
        catch (StudioAccountException exception) when (
            exception.StatusCode is System.Net.HttpStatusCode.Forbidden or
                System.Net.HttpStatusCode.NotFound)
        {
            if (!IsOperationContextCurrent(operationContext))
            {
                SetOperationStatus(
                    operationId,
                    "cloud_sync",
                    "cancelled",
                    "cloud_sync_account_or_project_context_changed",
                    "Cloud Sync цуцлагдлаа: бүртгэл эсвэл төсөл өөрчлөгдсөн тул хуучин access үр дүнг хэрэглээгүй.");
                return;
            }
            string reasonCode = DiagnosticReasonCode(exception, "cloud_sync_access_blocked");
            string shortOperationId = operationId[..Math.Min(8, operationId.Length)];
            RecordDiagnosticOperation(
                operationId,
                "cloud_sync",
                "blocked",
                reasonCode,
                "Cloud Sync зогслоо: сервер төслийг өгсөнгүй.",
                exception);
            PersistCloudSyncFailure(
                "cloud_sync",
                "blocked",
                $"Cloud Sync зогслоо: сервер төслийг өгсөнгүй ({exception.Message}) [reason: {reasonCode}; operation: {shortOperationId}]");

            // 🔴 THIS USED TO CLOSE THE PROJECT UNCONDITIONALLY. A 403/404 here
            // was read as «your access has ended», the person was told their
            // project had been removed from their list, and the workspace shut -
            // on a refusal the server sends for four different reasons, the
            // commonest of which is a seat that simply has not been assigned
            // this project.
            StudioProjectAccessVerdict verdict = StudioProjectAccessRefusal.Read(
                exception.ErrorCode, exception.Message, SeatedAsBot);
            if (verdict.ProjectEnded)
                CloseCurrentCloudProjectAfterAccessEnded(verdict.Sentence);
            else
                SetStatus(verdict.Sentence + $" [reason: {reasonCode}; operation: {shortOperationId}]");
            _ = RefreshProjectsAsync();
        }
        catch (Exception exception) when (
            exception is StudioAccountException or
                HttpRequestException or
                IOException or
                InvalidDataException or
                TaskCanceledException)
        {
            if (!IsOperationContextCurrent(operationContext))
            {
                SetOperationStatus(
                    operationId,
                    "cloud_sync",
                    "cancelled",
                    "cloud_sync_account_or_project_context_changed",
                    "Cloud Sync цуцлагдлаа: бүртгэл эсвэл төсөл өөрчлөгдсөн тул хуучин хүсэлтийн үр дүнг хэрэглээгүй.",
                    exception);
                return;
            }
            SetOperationStatus(
                operationId,
                "cloud_sync",
                "error",
                DiagnosticReasonCode(exception, "cloud_sync_inspection_failed"),
                "Cloud ERA Sync шалгалт амжилтгүй: " + exception.Message,
                exception);
        }
        finally
        {
            syncPreparationInProgress = false;
            RefreshSyncUi();
            bool operationContextStillCurrent =
                IsOperationContextCurrent(operationContext);
            if (operationContextStillCurrent)
            {
                FlushDeferredPackageResults();
                if (assetSourceChangePendingDuringSync)
                {
                    assetSourceChangePendingDuringSync = false;
                    OnAssetSourcesChanged();
                }
            }
            else
            {
                deferredPackageResults.Clear();
                assetSourceChangePendingDuringSync = false;
            }
            if (resumeSourceIntakeAfterSync && operationContextStillCurrent)
            {
                await RescanOpenedProjectPackagesAsync(
                    sourceRescanProjectId,
                    sourceRescanProjectPath);
            }
        }
    }

    /// <summary>
    /// Writes what a sync could not send, and why, into the project's sync
    /// note - the one place that outlives the session.
    /// </summary>
    private void RecordBlockedSyncNote(CloudSyncPreviewPlan plan)
    {
        string blocked = plan.BlockedSummary();
        if (blocked.Length == 0)
            return;
        state.Project.Cloud.LastSyncNote = blocked;
        state.SaveProject();
    }

    private async Task SyncCurrentProjectAsync(
        CloudSyncPreviewPlan plan,
        string operationId,
        StudioOperationContext operationContext,
        long sourceSnapshotVersion)
    {
        if (!StudioRefreshSyncOperationPolicy.CanStartCloudSync(
                state.HasOpenProject,
                projectAccessRefreshInProgress: false,
                sourceRefreshInProgress,
                syncInProgress))
        {
            SetOperationStatus(
                operationId,
                "cloud_sync",
                "blocked",
                sourceRefreshInProgress
                    ? "cloud_sync_blocked_by_source_refresh"
                    : "cloud_sync_already_running",
                sourceRefreshInProgress
                    ? "Cloud Sync зогслоо: Source Refresh ажиллаж байна."
                    : "Cloud Sync аль хэдийн ажиллаж байна.");
            return;
        }
        if (!await EnsureSignedInAsync())
        {
            SetOperationStatus(
                operationId,
                "cloud_sync",
                "blocked",
                "cloud_sync_sign_in_required",
                "Cloud Sync зогслоо: Studio бүртгэлээр нэвтрээгүй.");
            return;
        }
        RequireOperationContext(operationContext, "cloud_sync_start");
        StudioSourceSyncSnapshotGuard.Require(
            state.Library,
            sourceSnapshotVersion,
            "cloud_sync_start");

        ProjectCloudLink cloud = state.Project.Cloud;
        if (!cloud.Origin.Equals(ProjectOrigins.Cloud, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(cloud.ServerProjectId))
        {
            SetOperationStatus(
                operationId,
                "cloud_sync",
                "blocked",
                "cloud_sync_project_not_linked",
                "Энэ локал төсөл Cloud ERA project-той холбогдоогүй байна.");
            return;
        }

        syncInProgress = true;
        cloud.SyncStatus = ProjectSyncStatuses.Syncing;
        cloud.LastSyncError = "";
        state.SaveProject();
        RefreshSyncUi();
        RecordDiagnosticOperation(
            operationId,
            "cloud_sync",
            "progress",
            "cloud_sync_upload_started",
            "Canonical Cloud snapshot татаж, зөвшөөрөгдсөн локал өөрчлөлтүүдийг илгээж эхэллээ.");
        try
        {
            state.SaveProject();

            CloudSyncPreviewPlan currentAuthority = CloudSyncPreviewPlanner.Build(
                state.Project,
                account.Current?.Email,
                Environment.MachineName,
                new StudioCloudProjectRefreshResult(false, null),
                StudioDeviceIdentity.Fingerprint,
                hasVerifiedDocumentPayload: document =>
                    state.ProjectPath is not null &&
                    StudioAuxiliarySourceLocalityPolicy.HasVerifiedPayload(
                        state.ProjectPath,
                        document),
                hasVerifiedVisualizationPayload: image =>
                    state.ProjectPath is not null &&
                    StudioAuxiliarySourceLocalityPolicy.HasVerifiedPayload(
                        state.ProjectPath,
                        image));
            bool canUploadProjectInformation =
                plan.AuthorizeProjectInformation &&
                currentAuthority.AuthorizeProjectInformation;
            bool canUploadCompanyAssignment =
                plan.AuthorizeCompanyAssignment &&
                currentAuthority.AuthorizeCompanyAssignment;
            bool canUploadBuildingComposition =
                plan.AuthorizeBuildingComposition &&
                currentAuthority.AuthorizeBuildingComposition;
            bool canUploadCanonicalTitleBlock =
                plan.AuthorizeCanonicalTitleBlock &&
                currentAuthority.AuthorizeCanonicalTitleBlock;

            if (canUploadCompanyAssignment)
            {
                await ConfirmPendingProjectCompanyAssignmentAsync();
                RequireOperationContext(
                    operationContext,
                    "cloud_sync_company_assignment");
                StudioSourceSyncSnapshotGuard.Require(
                    state.Library,
                    sourceSnapshotVersion,
                    "cloud_sync_company_assignment");
            }
            cloud.SyncStatus = ProjectSyncStatuses.Syncing;
            state.SaveProject();

            string projectId = cloud.ServerProjectId;
            PendingProjectInformationUpdate? pendingInformation = cloud.PendingProjectInformation;
            ProjectInformationReconciliationResult? informationReconciliation = null;
            string projectInformationNotice = "";
            StudioCloudProjectDetail canonical;
            if (pendingInformation is not null && canUploadProjectInformation)
            {
                SetStatus("Хүлээгдэж буй төслийн мэдээллийг Cloud ERA руу илгээж байна...");
                StudioCloudProjectInformationUpdateRequest informationRequest =
                    ToCloudProjectInformationRequest(pendingInformation);
                canonical = await account.UpdateProjectInformationAsync(
                    projectId,
                    informationRequest,
                    ProjectInformationSaveReconciler.RequireBaseConcurrencyToken(
                        pendingInformation));
                RequireCloudSyncContext(
                    operationContext,
                    sourceSnapshotVersion,
                    "cloud_sync_project_information_upload");
                informationReconciliation = ProjectInformationSaveReconciler.Compare(
                    informationRequest,
                    canonical,
                    pendingInformation.QueuedAtUtc,
                    pendingInformation.BaseConcurrencyToken);
                cloud.PendingProjectInformation = informationReconciliation.PendingUpdate;
                if (!informationReconciliation.AcceptedByServer)
                    projectInformationNotice = BuildCanonicalDifferenceNotice(informationReconciliation.Differences);
            }
            else
            {
                SetStatus("Cloud ERA серверийн төслийн мэдээллийг татаж байна...");
                canonical = await account.GetProjectAsync(projectId);
                RequireCloudSyncContext(
                    operationContext,
                    sourceSnapshotVersion,
                    "cloud_sync_project_information_download");
            }
            state.LinkCurrentProjectToCloud(
                canonical,
                account.Current!.ServerUrl,
                account.Current.Email,
                preserveCreation: true,
                preserveSyncState: true);
            await ApplyCloudProjectRenderProfileAsync(canonical);
            RequireCloudSyncContext(
                operationContext,
                sourceSnapshotVersion,
                "cloud_sync_render_profile");
            cloud = state.Project.Cloud;
            cloud.SyncStatus = ProjectSyncStatuses.Syncing;
            state.SaveProject();

            ControlledDocumentSyncResult documentSync =
                await ReconcileAtdControlledDocumentAsync(
                    projectId,
                    canonical.Project.ConcurrencyToken,
                    allowUpload: canUploadProjectInformation);
            RequireCloudSyncContext(
                operationContext,
                sourceSnapshotVersion,
                "cloud_sync_controlled_document");
            if (canUploadProjectInformation &&
                documentSync.HasPendingOrConflict &&
                !documentSync.Uploaded)
            {
                state.SaveProject();
                BindProjectToUi();
                SetStatus("Sync зогслоо: " + documentSync.Message + " Локал АТД устгагдаагүй.");
                return;
            }
            if (documentSync.Uploaded)
            {
                canonical = await account.GetProjectAsync(projectId);
                RequireCloudSyncContext(
                    operationContext,
                    sourceSnapshotVersion,
                    "cloud_sync_post_document_snapshot");
                state.LinkCurrentProjectToCloud(
                    canonical,
                    account.Current!.ServerUrl,
                    account.Current.Email,
                    preserveCreation: true,
                    preserveSyncState: true);
                await ApplyCloudProjectRenderProfileAsync(canonical);
                RequireCloudSyncContext(
                    operationContext,
                    sourceSnapshotVersion,
                    "cloud_sync_post_document_render_profile");
                cloud = state.Project.Cloud;
                cloud.SyncStatus = ProjectSyncStatuses.Syncing;
                state.SaveProject();
            }

            SetStatus("Cloud ERA төслийн бүтэц болон empty template album-ыг шалгаж байна...");
            StudioCloudAlbum ensuredAlbum = await account.EnsureConceptAlbumAsync(projectId);
            RequireCloudSyncContext(
                operationContext,
                sourceSnapshotVersion,
                "cloud_sync_ensure_album");
            IReadOnlyList<ProjectSourceSyncCandidate> allPendingSourcePackages =
                ProjectCloudSyncMetadata.PendingSourcePackages(state.Project);
            IReadOnlyList<ProjectSourceSyncCandidate>
                authorizedLocalSourcePackages =
                    StudioSourceUploadScope.AuthorizedLocal(
                        state.Project,
                        allPendingSourcePackages,
                        account.Current?.Email,
                        StudioDeviceIdentity.Fingerprint);
            IReadOnlyList<ProjectSourceSyncCandidate> sourcePackages =
                authorizedLocalSourcePackages
                    .Where(plan.IsSourceAuthorized)
                    .Where(currentAuthority.IsSourceAuthorized)
                    .ToList();
            IReadOnlyList<string> allPendingAlbumComponents =
                ProjectCloudSyncMetadata.PendingAlbumComponents(state.Project);
            IReadOnlyList<string> authorizedPendingAlbumComponents =
                allPendingAlbumComponents
                    .Where(plan.IsComponentAuthorized)
                    .Where(currentAuthority.IsComponentAuthorized)
                    .Where(code =>
                        plan.HasCompatibleComponentClaim(
                            code,
                            currentAuthority))
                    .ToList();
            RememberSyncRefusedComponents(allPendingAlbumComponents, authorizedPendingAlbumComponents);
            IReadOnlyList<string> confirmedPendingAlbumComponents = [];
            IReadOnlyList<string> deferredPendingAlbumComponents = [];
            bool hasUnauthorizedPendingChanges =
                allPendingSourcePackages.Count != sourcePackages.Count ||
                allPendingAlbumComponents.Count != authorizedPendingAlbumComponents.Count ||
                (state.Project.Cloud.PendingProjectInformation is not null &&
                 !canUploadProjectInformation) ||
                (state.Project.Foundation.DesignCompany.AssignmentSource.Equals(
                     "StudioCloudPending",
                     StringComparison.OrdinalIgnoreCase) &&
                 !canUploadCompanyAssignment) ||
                (state.Project.Cloud.BuildingCompositionPending &&
                 !canUploadBuildingComposition) ||
                (state.Project.Cloud.CanonicalTitleBlockPending &&
                 !canUploadCanonicalTitleBlock);
            foreach (ProjectSourceSyncCandidate source in sourcePackages)
            {
                StudioCloudSourcePackage acknowledgement = await account.RegisterSourcePackageAsync(
                    projectId,
                    new StudioCloudSourcePackageCreateRequest
                {
                    ExpectedBaseSourceId =
                        StudioSourcePackageConcurrency
                            .ExpectedBaseSourceId(
                                state.Project,
                                source),
                    SourceKey = source.SourceKey,
                    SourceApplication = source.SourceApplication,
                    SourcePurpose = source.SourcePurpose,
                    SourceDocumentReference = source.SourceDocumentReference,
                    ManifestId = source.ManifestId,
                    ManifestSchemaVersion = source.ManifestSchemaVersion,
                    ExportedAtUtc = source.ExportedAtUtc,
                    WorkPackageId = source.WorkPackageId,
                    SheetCount = source.SheetCount,
                    ContentHash = source.ContentHash,
                });
                RequireCloudSyncContext(
                    operationContext,
                    sourceSnapshotVersion,
                    "cloud_sync_source_registration");
                ProjectCloudSyncMetadata.ValidateSourceAcknowledgement(
                    source.ManifestId,
                    source.ContentHash,
                    acknowledgement.ManifestId,
                    acknowledgement.ContentHash);
                ProjectCloudSyncMetadata.BindCloudOwner(
                    source.Source,
                    acknowledgement.RegisteredBy);
            }

            // Server-side source registration can advance the canonical
            // project version. Pull it again so the PDF is generated from the
            // exact snapshot that the upload endpoint will accept.
            canonical = await account.GetProjectAsync(projectId);
            RequireCloudSyncContext(
                operationContext,
                sourceSnapshotVersion,
                "cloud_sync_post_source_snapshot");
            state.LinkCurrentProjectToCloud(
                canonical,
                account.Current!.ServerUrl,
                account.Current.Email,
                preserveCreation: true,
                preserveSyncState: true);
            await ApplyCloudProjectRenderProfileAsync(canonical);
            RequireCloudSyncContext(
                operationContext,
                sourceSnapshotVersion,
                "cloud_sync_post_source_render_profile");
            BindFoundationFieldsToUi();
            string canonicalProjectToken = canonical.Project.ConcurrencyToken;
            if (state.Project.Cloud.BuildingCompositionPending &&
                canUploadBuildingComposition)
            {
                SetStatus("Барилгын бүлэг болон хуудасны харьяаллыг Cloud ERA-д нэгтгэж байна...");
                StudioCloudBuildingCompositionUpdateRequest compositionRequest =
                    StudioBuildingCompositionSync.CreateUpdate(
                        state.Project,
                        state.Library,
                        StudioRuntimeSourceScope.AuthorizedSources(
                            state.Project,
                            account.Current?.Email,
                            StudioDeviceIdentity.Fingerprint));
                canonical = await account.UpdateBuildingCompositionAsync(
                    projectId,
                    compositionRequest,
                    canonicalProjectToken);
                RequireCloudSyncContext(
                    operationContext,
                    sourceSnapshotVersion,
                    "cloud_sync_building_composition");
                ProjectCloudSyncMetadata.MarkBuildingCompositionSynced(state.Project);
                state.LinkCurrentProjectToCloud(
                    canonical,
                    account.Current!.ServerUrl,
                    account.Current.Email,
                    preserveCreation: true,
                    preserveSyncState: true);
                await ApplyCloudProjectRenderProfileAsync(canonical);
                RequireCloudSyncContext(
                    operationContext,
                    sourceSnapshotVersion,
                    "cloud_sync_building_render_profile");
                cloud = state.Project.Cloud;
                cloud.SyncStatus = ProjectSyncStatuses.Syncing;
                state.SaveProject();
                BindFoundationFieldsToUi();
                canonicalProjectToken = canonical.Project.ConcurrencyToken;
            }

            IReadOnlyList<ProjectSourceSyncCandidate> localSources =
                StudioSourceUploadScope.AuthorizedLocal(
                    state.Project,
                    ProjectCloudSyncMetadata.SourcePackages(state.Project),
                    account.Current?.Email,
                    StudioDeviceIdentity.Fingerprint);
            IReadOnlyList<StudioCloudDesignPackage> designPackages =
                await account.ListDesignPackagesAsync(projectId);
            RequireCloudSyncContext(
                operationContext,
                sourceSnapshotVersion,
                "cloud_sync_design_packages");
            List<StudioCloudSourcePackage> activeServerSources =
                StudioCloudSourcePackageReconciliation.ActiveCanonical(
                    designPackages
                        .Where(item => item.DesignPackageType.Equals(
                            ProjectWorkspace.BuildingArchitectureConcept,
                            StringComparison.OrdinalIgnoreCase))
                        .SelectMany(item => item.SourcePackages))
                .ToList();
            List<StudioCloudSourcePackage> missingRemoteSources = activeServerSources
                .Where(server => !IsServerSourceAvailableLocally(
                    server,
                    localSources,
                    account.Current?.Email ?? ""))
                .ToList();

            IReadOnlyList<StudioCloudAlbum> albums = await account.ListAlbumsAsync(projectId);
            RequireCloudSyncContext(
                operationContext,
                sourceSnapshotVersion,
                "cloud_sync_album_list");
            StudioCloudAlbum serverAlbum = albums.FirstOrDefault(item =>
                    item.AlbumId.Equals(ensuredAlbum.AlbumId, StringComparison.OrdinalIgnoreCase))
                ?? albums.FirstOrDefault(item =>
                    StudioCloudAlbumSelection.IsBuildingAlbumType(item.AlbumType))
                ?? ensuredAlbum;
            StudioCloudAlbumRevision? currentRevision = serverAlbum.Revisions.FirstOrDefault(item =>
                item.RevisionId.Equals(serverAlbum.CurrentRevisionId, StringComparison.OrdinalIgnoreCase));
            string syncedAlbumHash = currentRevision?.PdfSha256 ?? "";
            string syncedRevisionId = currentRevision?.RevisionId ?? "";
            string syncNote;
            bool markOwnedAtdDocumentsAfterVerification = false;
            bool markAlbumRendererAfterVerification = false;
            // Once a canonical revision has a component manifest, every later
            // contribution is a component patch. A complete local mirror must
            // not regain permission to replace the whole shared album because
            // it may still lack generated content owned by another member.
            bool canPatchCurrentRevision = currentRevision is not null &&
                HasCompleteComponentManifest(currentRevision);
            bool canRecoverHistoricalManifest = currentRevision is not null &&
                StudioAlbumComponentIdentity.HasRecoverablePriorManifest(
                    currentRevision,
                    serverAlbum.Revisions);
            if (currentRevision is not null &&
                (canPatchCurrentRevision ||
                 canRecoverHistoricalManifest ||
                 missingRemoteSources.Count > 0 ||
                 serverAlbum.CanonicalReflowRequired))
            {
                bool manifestBootstrapped = false;
                if (currentRevision is not null && !HasCompleteComponentManifest(currentRevision))
                {
                    SetStatus("Хуучин Cloud album-д component manifest аюулгүй үүсгэх боломжийг шалгаж байна...");
                    StudioCloudAlbumRevision? bootstrapped =
                        await TryBootstrapAlbumComponentManifestAsync(
                            projectId,
                            serverAlbum,
                            currentRevision,
                            activeServerSources);
                    RequireCloudSyncContext(
                        operationContext,
                        sourceSnapshotVersion,
                        "cloud_sync_manifest_bootstrap");
                    if (bootstrapped is not null)
                    {
                        currentRevision = bootstrapped;
                        canonical = await account.GetProjectAsync(projectId);
                        RequireCloudSyncContext(
                            operationContext,
                            sourceSnapshotVersion,
                            "cloud_sync_post_bootstrap_snapshot");
                        state.LinkCurrentProjectToCloud(
                            canonical,
                            account.Current!.ServerUrl,
                            account.Current.Email,
                            preserveCreation: true,
                            preserveSyncState: true);
                        canonicalProjectToken = canonical.Project.ConcurrencyToken;
                        manifestBootstrapped = true;
                    }
                }
                IReadOnlyList<string> rendererMigrationCodes = currentRevision is null
                    ? []
                    : PrepareAlbumRendererMigration(currentRevision);
                int pendingComponentCount = authorizedPendingAlbumComponents.Count;
                bool shouldDispatchComponentMerge =
                    StudioCanonicalAlbumReflowPolicy.ShouldDispatchComponentMerge(
                        serverAlbum,
                        sourcePackages.Count,
                        pendingComponentCount);
                if (!shouldDispatchComponentMerge)
                {
                    syncNote = manifestBootstrapped
                        ? "Одоогийн Cloud album-ийн component manifest SHA-256 тулгалтаар баталгаажлаа. " +
                          $"{missingRemoteSources.Count} remote source хэвээр хадгалагдсан."
                        : $"{missingRemoteSources.Count} remote source энэ төхөөрөмжид байхгүй. " +
                          "Локал contribution өөрчлөгдөөгүй тул canonical album дахин upload хийгдээгүй.";
                }
                else
                {
                    if (currentRevision is null)
                    {
                        throw new InvalidOperationException(
                            "Remote source-той төсөлд component merge хийх current Cloud album алга. " +
                            "Бүх source-той төхөөрөмжөөс нэг удаа бүтэн Sync хийнэ үү.");
                    }

                    SetStatus(serverAlbum.CanonicalReflowRequired &&
                        sourcePackages.Count == 0 &&
                        pendingComponentCount == 0
                            ? "Серверийн canonical хуудасны дарааллыг metadata-only reflow-оор сэргээж байна..."
                            : $"{missingRemoteSources.Count} remote source локалд байхгүй. " +
                              "Зөвхөн энэ төхөөрөмжийн өөрчлөгдсөн бүрдлийг Cloud album-д merge хийж байна...");
                    AlbumComponentMergeOutcome outcome = await MergePendingAlbumComponentsAsync(
                        projectId,
                        serverAlbum,
                        currentRevision,
                        canonicalProjectToken,
                        sourcePackages,
                        authorizedPendingAlbumComponents,
                        activeServerSources,
                        rendererMigrationCodes);
                    RequireCloudSyncContext(
                        operationContext,
                        sourceSnapshotVersion,
                        "cloud_sync_component_merge");
                    currentRevision = outcome.Revision;
                    confirmedPendingAlbumComponents = outcome.ComponentCodes;
                    deferredPendingAlbumComponents =
                        outcome.DeferredComponentCodes;
                    syncedAlbumHash = outcome.Revision.PdfSha256.Trim().ToLowerInvariant();
                    syncedRevisionId = outcome.Revision.RevisionId;
                    markOwnedAtdDocumentsAfterVerification =
                        confirmedPendingAlbumComponents.Contains(
                            ProjectCloudSyncMetadata.ApprovedAtdComponentCode,
                            StringComparer.OrdinalIgnoreCase);
                    markAlbumRendererAfterVerification =
                        rendererMigrationCodes.Count > 0;
                    syncNote = outcome.ComponentCount == 0 &&
                        serverAlbum.CanonicalReflowRequired
                        ? $"Сервер canonical дарааллыг R{outcome.Revision.RevisionNumber}-д metadata-only reflow хийж баталгаажууллаа."
                        : outcome.ComponentCount == 0
                        ? $"{missingRemoteSources.Count} remote source хадгалагдсан; component өөрчлөлт байгаагүй."
                        : $"{outcome.ComponentCount} component Cloud album R{outcome.Revision.RevisionNumber}-д merge хийгдлээ. " +
                          $"Бусад {missingRemoteSources.Count} remote source хэвээр хадгалагдсан.";
                    if (outcome.DeferredComponentCodes.Count > 0)
                    {
                        syncNote +=
                            $" Энэ төхөөрөмж дээр render хийх боломжгүй {outcome.DeferredComponentCodes.Count} " +
                            "барилгын дэд нүүрийг Cloud хувилбараас устгалгүй pending хэвээр үлдээлээ.";
                    }
                }
            }
            else if (hasUnauthorizedPendingChanges)
            {
                syncNote =
                    "Энэ mirror-д өөр эзэмшигчийн эсвэл admin эрх шаардсан pending өөрчлөлт байна. " +
                    "Canonical album-ыг бүтнээр нь солихгүйгээр эрхтэй source metadata-г бүртгэлээ; " +
                    "эрхгүй өөрчлөлт локалд pending хэвээр үлдлээ.";
            }
            else
            {
                int expectedSheetCount = localSources.Sum(item => item.SheetCount);
                int loadedSheetCount = state.Library.Snapshot().Count;
                if (loadedSheetCount < expectedSheetCount)
                {
                    syncNote = $"Source metadata sync хийгдсэн; {expectedSheetCount - loadedSheetCount} sheet local library-д уншигдаагүй тул album PDF солигдоогүй.";
                }
                else
                {
                    RequireCloudSyncContext(
                        operationContext,
                        sourceSnapshotVersion,
                        "cloud_sync_album_build_start");
                    SetStatus(localSources.Count == 0
                        ? "Studio-ийн автомат хуудаснуудаар album revision бэлтгэж байна..."
                        : "Бүх source бүрэн байна. Studio album revision бэлтгэж байна...");
                    AlbumBuildResult build = BuildLatestAlbum(
                        collectUi: false,
                        reconcileLinkedProjectAssets: false);
                    RequireCloudSyncContext(
                        operationContext,
                        sourceSnapshotVersion,
                        "cloud_sync_album_build_complete");
                    cloud.SyncStatus = ProjectSyncStatuses.Syncing;
                    state.SaveProject();
                    string localHash = state.Project.PrimaryAlbum.LastPdfSha256;
                    StudioCloudAlbumRevision syncedRevision;
                    List<StudioCloudAlbumSection> componentManifest =
                        CreateCanonicalComponentManifest(build, activeServerSources);
                    if (currentRevision != null &&
                        StudioAlbumRevisionAcknowledgementPolicy
                            .SourceUploadSha256(currentRevision)
                            .Equals(
                            localHash,
                            StringComparison.OrdinalIgnoreCase) &&
                        ComponentManifestsEqual(
                            componentManifest,
                            currentRevision.SectionManifest))
                    {
                        syncedRevision = currentRevision;
                    }
                    else
                    {
                        // Publish the PDF and its first complete component
                        // manifest as one server-side revision.
                        syncedRevision = await account.UploadAlbumRevisionAsync(
                            projectId,
                            serverAlbum.AlbumId,
                            build.OutputPath,
                            build.PageCount,
                            state.Project.PrimaryAlbum.LastPageSizeSummary,
                            canonicalProjectToken,
                            expectedBaseRevisionId: currentRevision?.RevisionId,
                            componentManifest: componentManifest);
                        RequireCloudSyncContext(
                            operationContext,
                            sourceSnapshotVersion,
                            "cloud_sync_album_upload");
                    }
                    ProjectCloudSyncMetadata.ValidateAlbumAcknowledgement(
                        localHash,
                        StudioAlbumRevisionAcknowledgementPolicy
                            .SourceUploadSha256(syncedRevision),
                        syncedRevision.RevisionId);
                    currentRevision = syncedRevision;
                    confirmedPendingAlbumComponents =
                        authorizedPendingAlbumComponents;
                    syncedAlbumHash = syncedRevision.PdfSha256.Trim().ToLowerInvariant();
                    syncedRevisionId = syncedRevision.RevisionId;
                    syncNote = localSources.Count == 0
                        ? $"Studio-ийн автомат {build.PageCount} хуудастай album R{syncedRevision.RevisionNumber} sync хийгдлээ."
                        : $"Бүтэн album R{syncedRevision.RevisionNumber} sync хийгдлээ.";
                }
            }

            string publishedTitleBlockSignature = "";
            string expectedTitleBlockSignature =
                PdfSharpAlbumWriter.ComputeCanonicalTitleBlockSignature(
                    state.CreateAlbumBuildProject(
                        reconcileLinkedProjectAssets: false));
            bool titleBlockPublicationRequired =
                state.Project.Cloud.CanonicalTitleBlockPending ||
                !state.Project.Cloud.LastPublishedTitleBlockSignature.Equals(
                    expectedTitleBlockSignature,
                    StringComparison.OrdinalIgnoreCase);
            if (canUploadCanonicalTitleBlock &&
                titleBlockPublicationRequired &&
                currentRevision is not null &&
                HasCompleteComponentManifest(currentRevision))
            {
                SetStatus(
                    "Төслийн болон байгууллагын каноник мэдээллийг бүх хуудасны булангийн хүснэгтэд шинэчилж байна...");
                CanonicalTitleBlockPublicationOutcome titleBlockOutcome =
                    await PublishCanonicalTitleBlockRevisionAsync(
                        projectId,
                        serverAlbum.AlbumId,
                        currentRevision);
                RequireCloudSyncContext(
                    operationContext,
                    sourceSnapshotVersion,
                    "cloud_sync_title_block_publication");
                currentRevision = titleBlockOutcome.Revision;
                syncedAlbumHash = currentRevision.PdfSha256.Trim().ToLowerInvariant();
                syncedRevisionId = currentRevision.RevisionId;
                publishedTitleBlockSignature = titleBlockOutcome.Signature;
                syncNote += titleBlockOutcome.Uploaded
                    ? $" Каноник төсөл/байгууллагын мэдээлэл R{currentRevision.RevisionNumber}-д шинэчлэгдлээ."
                    : " Каноник төсөл/байгууллагын мэдээлэл аль хэдийн шинэ байсан.";
            }

            StudioCloudProjectDetail latest = await account.GetProjectAsync(projectId);
            RequireCloudSyncContext(
                operationContext,
                sourceSnapshotVersion,
                "cloud_sync_verification_snapshot");
            state.LinkCurrentProjectToCloud(
                latest,
                account.Current!.ServerUrl,
                account.Current.Email,
                preserveCreation: true,
                preserveSyncState: true);
            await ApplyCloudProjectRenderProfileAsync(latest);
            RequireCloudSyncContext(
                operationContext,
                sourceSnapshotVersion,
                "cloud_sync_verification_render_profile");
            IReadOnlyList<StudioCloudAlbum> verificationAlbums =
                await account.ListAlbumsAsync(projectId);
            RequireCloudSyncContext(
                operationContext,
                sourceSnapshotVersion,
                "cloud_sync_verification_album_list");
            // A sync that had nothing to write has nothing to acknowledge. It
            // used to fail here for the absence of a write it never needed to
            // make, which left every later sync of an up-to-date album in error.
            if (string.IsNullOrWhiteSpace(syncedRevisionId) ||
                string.IsNullOrWhiteSpace(syncedAlbumHash))
            {
                // The album this sync worked on, or the project's only album -
                // an id that never matched is exactly how this fell through to
                // an empty acknowledgement.
                StudioCloudAlbum? verificationAlbum = verificationAlbums.FirstOrDefault(item =>
                        item.AlbumId.Equals(serverAlbum.AlbumId, StringComparison.OrdinalIgnoreCase))
                    ?? (verificationAlbums.Count == 1 ? verificationAlbums[0] : null);
                StudioCloudAlbumRevision? serverCurrent = verificationAlbum?.Revisions
                    .FirstOrDefault(item => item.RevisionId.Equals(
                        verificationAlbum.CurrentRevisionId,
                        StringComparison.OrdinalIgnoreCase));
                if (serverCurrent is not null)
                {
                    syncedRevisionId = serverCurrent.RevisionId;
                    syncedAlbumHash = serverCurrent.PdfSha256.Trim().ToLowerInvariant();
                }
                else
                {
                    RecordDiagnosticOperation(
                        operationId,
                        "cloud_sync",
                        "warning",
                        "cloud_sync_album_revision_unresolved",
                        $"Album {serverAlbum.AlbumId} current revision was not in the " +
                        $"{verificationAlbums.Count} album(s) returned; current id " +
                        $"'{verificationAlbum?.CurrentRevisionId}', " +
                        $"{verificationAlbum?.Revisions.Count ?? 0} revision(s) listed.");
                }
            }

            // A project whose album has never had a revision written has nothing
            // to acknowledge. The sync still did its work; failing here made
            // every sync of such a project report an error it could not act on.
            StudioCloudAlbum? currentServerAlbum = verificationAlbums.FirstOrDefault(item =>
                    item.AlbumId.Equals(serverAlbum.AlbumId, StringComparison.OrdinalIgnoreCase))
                ?? (verificationAlbums.Count == 1 ? verificationAlbums[0] : null);
            if (currentServerAlbum is null || currentServerAlbum.Revisions.Count == 0)
            {
                syncNote += " Cloud альбом хараахан үүсээгүй тул баталгаажуулах хувилбар алга.";
            }
            else
            {
            StudioCloudAlbumRevision verifiedRevision =
                StudioCanonicalAlbumSyncVerifier.Verify(
                    verificationAlbums,
                    serverAlbum.AlbumId,
                    syncedRevisionId,
                    syncedAlbumHash);
            Dictionary<string, string> verifiedPendingCodeMap =
                authorizedPendingAlbumComponents
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        code => code,
                        code => CanonicalPendingComponentCode(
                            code,
                            CurrentCloudOwnerEmail()),
                        StringComparer.OrdinalIgnoreCase);
            IReadOnlyList<string> verifiedPresentPendingComponents =
                StudioAlbumComponentAcknowledgementPolicy
                    .ConfirmedPendingCodes(
                        verifiedPendingCodeMap,
                        verifiedRevision.SectionManifest,
                        [],
                        deferredPendingAlbumComponents);
            confirmedPendingAlbumComponents =
                confirmedPendingAlbumComponents
                    .Concat(verifiedPresentPendingComponents)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            syncedRevisionId = verifiedRevision.RevisionId.Trim();
            syncedAlbumHash = verifiedRevision.PdfSha256.Trim().ToLowerInvariant();
            CloudAlbumCacheRefreshResult verifiedAlbumRefresh =
                await RefreshCloudAlbumPreviewAsync(
                    projectId,
                    verificationAlbums,
                    serverAlbum.AlbumId);
            RequireCloudSyncContext(
                operationContext,
                sourceSnapshotVersion,
                "cloud_sync_verification_album_download");
            if (!verifiedAlbumRefresh.HasCurrentAlbum ||
                !verifiedAlbumRefresh.RevisionId.Equals(
                    syncedRevisionId,
                    StringComparison.OrdinalIgnoreCase) ||
                !verifiedAlbumRefresh.Sha256.Equals(
                    syncedAlbumHash,
                    StringComparison.OrdinalIgnoreCase))
            {
                // Name what actually went wrong. The album is already on the server at this
                // point, so a bare "could not be verified" sent people looking at the upload.
                string detail = !string.IsNullOrWhiteSpace(verifiedAlbumRefresh.FailureReason)
                    ? verifiedAlbumRefresh.FailureReason
                    : !verifiedAlbumRefresh.HasCurrentAlbum
                        ? "the server album has no downloadable current revision"
                        : $"expected R{syncedRevisionId} {syncedAlbumHash}, cached " +
                          $"R{verifiedAlbumRefresh.RevisionId} {verifiedAlbumRefresh.Sha256}";
                throw new InvalidDataException(
                    "Canonical album PDF could not be downloaded and verified after sync: " + detail);
            }
            }
            foreach (ProjectSourceSyncCandidate source in sourcePackages)
                ProjectCloudSyncMetadata.MarkSourceSynced(source);
            ProjectCloudSyncMetadata.MarkAlbumComponentsSyncedForBinding(
                state.Project,
                confirmedPendingAlbumComponents,
                account.Current?.Email,
                StudioDeviceIdentity.Fingerprint,
                currentAuthority.ComponentClaimAcknowledgements(
                    confirmedPendingAlbumComponents));
            if (markOwnedAtdDocumentsAfterVerification)
                MarkOwnedAtdDocumentsSynced(CurrentCloudOwnerEmail());
            if (markAlbumRendererAfterVerification)
                MarkAlbumRendererCurrent();
            ProjectCloudSyncMetadata.MarkSynced(
                state.Project,
                syncedAlbumHash,
                syncedRevisionId,
                latest.Project.ConcurrencyToken,
                DateTimeOffset.UtcNow,
                syncNote);
            string finalTitleBlockSignature =
                PdfSharpAlbumWriter.ComputeCanonicalTitleBlockSignature(
                    state.CreateAlbumBuildProject(
                        reconcileLinkedProjectAssets: false));
            if (!string.IsNullOrWhiteSpace(publishedTitleBlockSignature) &&
                publishedTitleBlockSignature.Equals(
                    finalTitleBlockSignature,
                    StringComparison.OrdinalIgnoreCase))
            {
                ProjectCloudSyncMetadata.MarkCanonicalTitleBlockPublished(
                    state.Project,
                    finalTitleBlockSignature);
            }
            else if (canUploadCanonicalTitleBlock && titleBlockPublicationRequired)
            {
                ProjectCloudSyncMetadata.MarkCanonicalTitleBlockPending(state.Project);
            }
            if (ProjectCloudSyncMetadata.PendingSourcePackages(state.Project).Count > 0 ||
                ProjectCloudSyncMetadata.PendingAlbumComponents(state.Project).Count > 0 ||
                state.Project.Cloud.PendingProjectInformation is not null ||
                state.Project.Foundation.DesignCompany.AssignmentSource.Equals(
                    "StudioCloudPending",
                    StringComparison.OrdinalIgnoreCase) ||
                state.Project.Cloud.BuildingCompositionPending ||
                state.Project.Cloud.CanonicalTitleBlockPending)
            {
                state.Project.Cloud.SyncStatus = ProjectSyncStatuses.Pending;
            }
            ProjectCloudSyncMetadata.MarkCloudRefreshed(
                state.Project,
                latest.Project.ConcurrencyToken,
                DateTimeOffset.UtcNow);
            if (informationReconciliation is { AcceptedByServer: false, PendingUpdate: not null })
            {
                ProjectCloudSyncMetadata.MarkConflict(
                    state.Project,
                    informationReconciliation.PendingUpdate,
                    latest.Project.ConcurrencyToken,
                    projectInformationNotice);
            }
            state.SaveProject();
            BindProjectToUi();
            await RefreshProjectsAsync();
            RequireCloudSyncContext(
                operationContext,
                sourceSnapshotVersion,
                "cloud_sync_project_list_refresh");
            if (!string.IsNullOrWhiteSpace(projectInformationNotice))
            {
                SetOperationStatus(
                    operationId,
                    "cloud_sync",
                    "conflict",
                    "project_information_canonical_difference",
                    projectInformationNotice);
                return;
            }
            string blockedNotice = hasUnauthorizedPendingChanges
                ? " Эрхгүй өөрчлөлтүүд илгээгдээгүй, локал pending хэвээр үлдсэн."
                : "";
            SetOperationStatus(
                operationId,
                "cloud_sync",
                "completed",
                "cloud_sync_completed",
                $"Sync дууслаа: {sourcePackages.Count} source package. {syncNote}{blockedNotice}");
        }
        catch (StudioAccountException exception) when (
            exception.StatusCode is System.Net.HttpStatusCode.Conflict or
                System.Net.HttpStatusCode.PreconditionFailed)
        {
            RequireCloudSyncContext(
                operationContext,
                sourceSnapshotVersion,
                "cloud_sync_conflict");
            PendingProjectInformationUpdate pending = state.Project.Cloud.PendingProjectInformation
                ?? new PendingProjectInformationUpdate { QueuedAtUtc = DateTimeOffset.UtcNow };

            // 🔴 WHETHER THE BASE MOVED IS A FACT, NOT AN ASSUMPTION. The
            // sentence below promises the next attempt will go through, and that
            // is only true if this re-read actually landed.
            bool baseMoved = false;
            string rebaseFailureMn = "";
            try
            {
                StudioCloudProjectDetail latest = await account.GetProjectAsync(state.Project.Cloud.ServerProjectId);
                RequireCloudSyncContext(
                    operationContext,
                    sourceSnapshotVersion,
                    "cloud_sync_conflict_refresh");
                state.LinkCurrentProjectToCloud(
                    latest,
                    account.Current!.ServerUrl,
                    account.Current.Email,
                    preserveCreation: true,
                    preserveSyncState: true);

                // The base really did move to the server current. Proven not to
                // cost unsent work by RebasingKeepsUnsentWorkTests, which runs
                // this very call over a project holding work in every bucket.
                baseMoved = true;
            }
            catch (Exception refreshError) when (
                refreshError is StudioAccountException or HttpRequestException or TaskCanceledException)
            {
                rebaseFailureMn = refreshError.Message;
                state.Project.Cloud.LastSyncNote =
                    "Conflict илэрсэн боловч server snapshot refresh амжилтгүй: " + refreshError.Message;
            }

            ProjectCloudSyncMetadata.MarkConflict(
                state.Project,
                pending,
                state.Project.Cloud.ServerSnapshot.ConcurrencyToken,
                exception.Message);
            state.SaveProject();
            RefreshCloudLinkText();
            string reasonCode = DiagnosticReasonCode(
                exception,
                exception.StatusCode == System.Net.HttpStatusCode.PreconditionFailed
                    ? "project_concurrency_conflict"
                    : "cloud_sync_conflict");
            bool albumConflict = reasonCode.Contains("album", StringComparison.OrdinalIgnoreCase);

            // 🔴 THE SENTENCE READS WHAT HAPPENED RATHER THAN ASSUMING IT. The
            // old wording always ended «дахин синк хийхэд илгээгдэнэ» - press
            // again and it will go up - which is true only when the base moved
            // to the server's current one. When the re-read failed, that promise
            // sent the person round the same refusal again, and the loop it
            // describes is the loop it was building.
            StudioConflictOutcome outcome = baseMoved
                ? StudioConflictOutcome.Rebased(albumConflict)
                : StudioConflictOutcome.BaseUnchanged(albumConflict, rebaseFailureMn);

            SetOperationStatus(
                operationId,
                "cloud_sync",
                "conflict",
                reasonCode,
                outcome.Sentence,
                exception);
        }
        catch (StudioOperationContextChangedException)
        {
            throw;
        }
        catch (StudioSourceSyncSnapshotChangedException)
        {
            throw;
        }
        catch (Exception exception)
        {
            if (!IsOperationContextCurrent(operationContext))
            {
                throw new StudioOperationContextChangedException(
                    "cloud_sync_failure");
            }
            if (!StudioSourceSyncSnapshotGuard.IsCurrent(
                    state.Library,
                    sourceSnapshotVersion))
            {
                throw new StudioSourceSyncSnapshotChangedException(
                    "cloud_sync_failure");
            }
            if (state.HasOpenProject)
            {
                ProjectCloudSyncMetadata.MarkError(state.Project, exception.Message);
                state.SaveProject();
                RefreshCloudLinkText();
            }
            SetOperationStatus(
                operationId,
                "cloud_sync",
                "error",
                DiagnosticReasonCode(exception, "cloud_sync_failed"),
                "Sync алдаа: " + exception.Message,
                exception);
        }
        finally
        {
            syncInProgress = false;
            RefreshSyncUi();
        }
    }

    private static bool IsServerSourceAvailableLocally(
        StudioCloudSourcePackage server,
        IReadOnlyList<ProjectSourceSyncCandidate> localSources,
        string currentOwnerEmail)
    {
        string owner = (currentOwnerEmail ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(owner) ||
            !server.RegisteredBy.Equals(owner, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(server.SourceKey))
        {
            return localSources.Any(local =>
                local.SourceKey.Equals(server.SourceKey, StringComparison.OrdinalIgnoreCase) &&
                local.ContentHash.Equals(server.ContentHash, StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(ProjectCloudSyncMetadata.CloudOwnerEmail(local.Source)) ||
                 ProjectCloudSyncMetadata.CloudOwnerEmail(local.Source).Equals(
                     owner,
                     StringComparison.OrdinalIgnoreCase)));
        }

        if (localSources.Any(local =>
            local.ManifestId.Equals(server.ManifestId, StringComparison.OrdinalIgnoreCase) &&
            local.ContentHash.Equals(server.ContentHash, StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(ProjectCloudSyncMetadata.CloudOwnerEmail(local.Source)) ||
             ProjectCloudSyncMetadata.CloudOwnerEmail(local.Source).Equals(
                 owner,
                 StringComparison.OrdinalIgnoreCase))))
        {
            return true;
        }

        // RegisteredBy is audit metadata, not evidence that this device still
        // has the source package. Treat an unverified source as remote so a
        // stale or newly-created mirror can never publish a partial full PDF.
        return false;
    }

    private static string BuildProjectInformationConflictMessage(
        PendingProjectInformationUpdate local,
        ProjectWorkspace project,
        ProjectServerSnapshot server) =>
        ProjectInformationConflictReport.Describe(local, project, server);

    private void RefreshSyncUi()
    {
        RefreshCloudAlbumIndicator();
        if (!state.HasOpenProject)
        {
            cloudSyncButton.IsEnabled = false;
            return;
        }

        ProjectCloudLink cloud = state.Project.Cloud;
        bool linked = cloud.Origin.Equals(ProjectOrigins.Cloud, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(cloud.ServerProjectId);
        bool busy = StudioRefreshSyncOperationPolicy.IsBusy(
            refreshingCurrentProjectAccess,
            sourceRefreshInProgress,
            syncInProgress || syncPreparationInProgress);
        cloudSyncButton.IsEnabled = linked && account.IsSignedIn && !busy;
        cloudSyncButton.ToolTip = busy
            ? "Cloud ERA sync хийж байна"
            : !linked
                ? "Энэ төслийг Cloud ERA project-той холбоход sync идэвхжинэ"
                : !account.IsSignedIn
                    ? "Cloud Sync хийхийн тулд бүртгэлээрээ нэвтэрнэ үү"
                    : CanEditProjectContent()
                        ? "Cloud өөрчлөлтийг татаж merge хийгээд локал pending өөрчлөлтийг илгээнэ"
                        : "Cloud өөрчлөлтийг энэ төхөөрөмж рүү татаж шинэчилнэ";
    }

    /// <summary>
    /// Says, once per project open, that a source has deliveries waiting to be
    /// taken in. Without this the project looks exactly as it would if the
    /// drawing had never been sent.
    /// </summary>
    /// <summary>
    /// Says, once per project open, that this stage has no album template of
    /// its own. The substitute album works, which is why nobody noticed: only
    /// someone who knew what the stage should look like could tell.
    /// </summary>
    /// <summary>
    /// Says what the chosen corner table means. The consequence worth stating
    /// is not the size - that is in the label - but that AutoCAD and Revit
    /// follow the same choice, which nothing on this page would otherwise show.
    /// </summary>
    /// <summary>
    /// Writes the chosen corner table into the project and says whether it
    /// changed.
    /// </summary>
    /// <summary>
    /// The ciphers, the sheet date and the site location: typed on the project
    /// page, kept in the project file, never sent with the Cloud draft.
    /// Returns true when any of them changed.
    /// </summary>
    /// <remarks>
    /// 🔴 ONE METHOD FOR BOTH SAVE PATHS. On a Cloud project «Хадгалах» used
    /// only the draft that goes to the server, and these four are not in it -
    /// Batnasan's cipher and address were typed, saved and gone (2026-10-20).
    /// Like the corner table, they are written here once every guard has let
    /// the save through.
    /// </remarks>
    private bool ApplySelectedIdentityDetails()
    {
        ProjectWorkspace project = state.Project;
        ProjectInitiationBasis basis = project.Foundation.InitiationBasis;
        string generalCipher = generalDesignCipherBox.Text.Trim();
        string technicalCipher = technicalDesignCipherBox.Text.Trim();
        // Kept as the date somebody chose, not as "now". Cleared means the cell
        // stays empty on the sheet, which is the honest answer to "not entered".
        DateTimeOffset? sheetDate = sheetDatePicker.SelectedDate is { } chosen
            ? new DateTimeOffset(chosen.Date, TimeSpan.Zero)
            : null;

        // Told, never moved silently. The person typed that line when the only
        // field was «Төслийн хаяг»; the moment a location makes it the ADDITIONAL
        // half, they hear so. Its text is not touched - parsing an address into
        // codes guesses, and names repeat across the country.
        ProjectSiteLocation before = basis.SiteLocation;
        ProjectSiteLocation after = CaptureSiteLocationDraft();
        if (ProjectSiteAddress.TypedAddressBecomesAdditional(before, after, siteAddressBox.Text.Trim()))
            SetStatus(ProjectSiteAddress.TypedAddressMovedNoticeMn);

        bool changed =
            !string.Equals(project.Identity.GeneralDesignCipher ?? "", generalCipher, StringComparison.Ordinal) ||
            !string.Equals(project.Identity.TechnicalDesignCipher ?? "", technicalCipher, StringComparison.Ordinal) ||
            project.Identity.SheetDateUtc != sheetDate ||
            !string.Equals(
                System.Text.Json.JsonSerializer.Serialize(before),
                System.Text.Json.JsonSerializer.Serialize(after),
                StringComparison.Ordinal);

        project.Identity.GeneralDesignCipher = generalCipher;
        project.Identity.TechnicalDesignCipher = technicalCipher;
        project.Identity.SheetDateUtc = sheetDate;
        basis.SiteLocation = after;
        return changed;
    }

    private bool ApplySelectedCornerTable()
    {
        string chosen = AlbumCornerTableStyles.Normalize(
            (cornerTableBox.SelectedItem as ProjectCornerTableChoice)?.Value);
        if (string.Equals(state.Project.AlbumStyle.CornerTable, chosen, StringComparison.Ordinal))
            return false;

        state.Project.AlbumStyle.CornerTable = chosen;
        return true;
    }

    /// <summary>
    /// Says that AutoCAD and Revit read this choice when they open the
    /// project, so a session already open keeps drawing the old block.
    ///
    /// They have no way to be told; the project file is the only channel and
    /// they read it on load. The person who just made the change is the only
    /// one who can act on that, and this is the moment they can.
    /// </summary>
    private void ReportCornerTableChange()
    {
        ProjectCornerTableChoice? choice = cornerTableBox.SelectedItem as ProjectCornerTableChoice;
        SetStatus(
            $"Булангийн хүснэгт «{choice?.Label}» болов. " +
            "Нээлттэй байгаа AutoCAD, Revit төслөө дахин ачаалах хүртэл хуучин хүснэгтээр зурсаар байна.");
    }

    /// <summary>
    /// Writes the chosen concept cover into the project and says whether it
    /// changed. Same shape as the corner table beside it, and for the same
    /// reason: the value lives in the project file, so the choice has to be
    /// stored rather than held in the control.
    /// </summary>
    private void RefreshCornerTableHint() =>
        cornerTableHint.Text = ProjectCornerTableChoices.Explain(
            (cornerTableBox.SelectedItem as ProjectCornerTableChoice)?.Value);

    private void ReportAlbumTemplateFallbackOnOpen()
    {
        string? notice = ProjectAlbumTemplateResolver
            .DescribeCoverage(state.Project)
            .Notice;
        if (notice is not null)
            pendingOpenNotices.Add(notice);
    }

    /// <summary>
    /// Shows the notices gathered while a project was opening, once the code
    /// that opened it has had its say.
    ///
    /// These used to go straight to the status bar from inside the binding
    /// routine, and every caller sets a status of its own on the very next
    /// line - so the message was written and overwritten before a frame was
    /// drawn. It was a warning nobody could ever have seen, which is the
    /// failure this codebase keeps finding, built by hand.
    ///
    /// A stage with no album template of its own gets a dialog rather than a
    /// status line: the album that opens instead looks perfectly normal, so
    /// there is nothing on screen for a passing message to attach itself to.
    /// </summary>
    private void FlushOpenNoticesAfterCallerFinishes()
    {
        if (pendingOpenNotices.Count == 0)
            return;

        string[] notices = [.. pendingOpenNotices];
        pendingOpenNotices.Clear();
        Root.Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            new Action(() =>
            {
                if (!state.HasOpenProject)
                    return;

                string message = string.Join("\n\n", notices);
                SetStatus(notices[^1]);
                StudioMessageDialog.Show(
                    Window.GetWindow(Root),
                    message,
                    "Төсөл нээгдлээ",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }));
    }

    /// <summary>
    /// Offers to open the folder that actually holds this project's work, when
    /// the one on screen is not it.
    ///
    /// Fixing the OPEN flow was not enough: a person already sitting inside the
    /// empty twin never reaches that flow again. Their project is open, it shows
    /// no sources, and nothing on screen connects that to a folder they have
    /// never heard of. So the offer is made here, where they are - as a question
    /// with a button, not a line in the status bar nobody reads.
    ///
    /// It offers. It does not move, merge or delete anything.
    /// </summary>
    private void OfferBetterProjectFolderOnOpen()
    {
        if (!state.HasOpenProject)
            return;

        string current = state.ProjectPath ?? "";
        string identity = string.IsNullOrWhiteSpace(state.Project.Cloud.ServerProjectId)
            ? state.Project.ProjectId
            : state.Project.Cloud.ServerProjectId;
        if (current.Length == 0 || string.IsNullOrWhiteSpace(identity))
            return;

        int openSourceCount = state.Project.Sources.Count;
        LocalProjectFolder? better;
        try
        {
            better = ProjectFolderPlanner
                .Rank(new LocalProjectCatalog()
                    .ListProjectFolders()
                    .Where(folder => folder.ServerProjectId.Trim().Equals(
                        identity.Trim(),
                        StringComparison.OrdinalIgnoreCase)))
                .FirstOrDefault();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }

        // Only when the other folder genuinely holds more of the user's work.
        // Equal or fewer sources is not a reason to send anyone anywhere.
        if (better is null ||
            better.LocalSourceCount <= openSourceCount ||
            string.Equals(
                Path.GetFullPath(better.ProjectPath),
                Path.GetFullPath(current),
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string betterFolder = ProjectWorkspacePaths.GetProjectFolder(better.ProjectPath);
        string openFolder = ProjectWorkspacePaths.GetProjectFolder(current);
        Root.Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            new Action(async () =>
            {
                if (!state.HasOpenProject)
                    return;
                if (StudioMessageDialog.Show(
                        Window.GetWindow(Root),
                        "Энэ төслийн ажлын файлууд өөр хавтсанд байна." + Environment.NewLine + Environment.NewLine +
                        $"Одоо нээлттэй: {openFolder}" + Environment.NewLine +
                        $"    эх үүсвэр: {openSourceCount}" + Environment.NewLine + Environment.NewLine +
                        $"Ажлын файлтай: {betterFolder}" + Environment.NewLine +
                        $"    эх үүсвэр: {better.LocalSourceCount}" + Environment.NewLine + Environment.NewLine +
                        "Ажлын файлтай хавтсыг нээх үү? (Хавтас нэгтгэх, устгах ажиллагаа хийгдэхгүй.)",
                        "Төслийн хавтас",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    SetStatus($"Ажлын файлтай хавтас: {betterFolder}");
                    return;
                }

                await OpenProjectAsync(better.ProjectPath);
            }));
    }

    private void ReportPendingDeliveriesOnOpen()
    {
        int sources = 0;
        int packages = 0;
        foreach (ProjectDesignSource source in state.Project.Sources)
        {
            PendingSourcePackageSurvey pending = SurveyPendingDeliveries(source);
            if (!pending.Any)
                continue;
            sources++;
            packages += pending.Count;
        }
        if (packages == 0)
            return;

        pendingOpenNotices.Add(sources == 1
            ? $"{packages} шинэ багц уншигдаагүй байна. Төслийн үүлэн товчийг дарна уу."
            : $"{sources} эх үүсвэрт нийт {packages} шинэ багц уншигдаагүй байна. Төслийн үүлэн товчийг дарна уу.");
    }

    private void BindProjectToUi()
    {
        if (!state.HasOpenProject)
        {
            return;
        }

        if (!string.Equals(
                boundAlbumProjectId,
                state.Project.ProjectId,
                StringComparison.OrdinalIgnoreCase))
        {
            ResetAlbumPreviewForProjectChange();
            boundAlbumProjectId = state.Project.ProjectId;
            ReportAlbumTemplateFallbackOnOpen();
        }

        // Deliveries that arrived while this project was closed are the one
        // thing a user cannot discover by looking: the project simply shows
        // nothing new. Said once per OPEN, not once per project - reopening the
        // SAME project is exactly when a delivery has had time to arrive, and
        // the id-based gate above stayed silent through all of it.
        if (reportedDeliveriesForWorkspaceEpoch != state.WorkspaceEpoch)
        {
            reportedDeliveriesForWorkspaceEpoch = state.WorkspaceEpoch;
            ReportPendingDeliveriesOnOpen();
            OfferBetterProjectFolderOnOpen();
        }
        FlushOpenNoticesAfterCallerFinishes();
        DiscardStaleCanonicalTitleBlockPreview();
        lastAlbumPath = ResolveCurrentProjectAlbumPath();
        foundationEditMode = false;
        foundationEditBaseConcurrencyToken = "";
        var project = state.Project;
        var assignment = project.Foundation.DesignCompany;
        var company = assignment.OrganizationSnapshot;

        BindFoundationFieldsToUi();
        RefreshFoundationEditUi();

        var atd = project.Foundation.PlanningTask;
        atdParticipantsList.ItemsSource = atd.AuthorityMembers
            .Select(member => new MemberRow(
                MongolianPersonNameFormatter.ForDisplay(
                    member.FamilyName,
                    member.GivenName,
                    member.FullName),
                string.Join(", ", member.Roles),
                member.Email))
            .ToList();

        companyDisplayNameBox.Text = CompanyDisplayName(company);
        companyNameBox.Text = company.Name;
        companyRegistrationBox.Text = company.RegistrationNumber;
        companyOrganizationIdBox.Text = string.IsNullOrWhiteSpace(assignment.OrganizationId)
            ? company.OrganizationId
            : assignment.OrganizationId;
        companyShortNameBox.Text = company.ShortName;
        companyAddressBox.Text = company.Address;
        companyPhoneBox.Text = company.Phone;
        companyEmailBox.Text = company.Email;
        companyWebSiteBox.Text = company.WebSite;
        companyLogoBox.Text = company.LogoPath;
        companyAssignmentText.Text = string.IsNullOrWhiteSpace(CompanyDisplayName(company))
            ? "Зураг төслийн байгууллага сонгогдоогүй"
            : CompanyDisplayName(company);
        companyAssignmentPolicyText.Text = ProjectCompanyAssignmentDescription(project);
        companyDocumentAvailabilityText.Text =
            ProjectCompanyDocumentAvailability.Describe(project) ?? "";
        RefreshProjectCompanySelectorUi();

        foreach (TextBox box in new[]
                 {
                     companyNameBox,
                     companyDisplayNameBox,
                     companyRegistrationBox,
                     companyOrganizationIdBox,
                     companyShortNameBox,
                     companyAddressBox,
                     companyPhoneBox,
                     companyEmailBox,
                     companyWebSiteBox,
                     companyLogoBox,
                 })
        {
            box.IsReadOnly = true;
        }

        albumTitleBox.Text = state.Album.Title;
        RefreshCloudLinkText();
        RefreshProjectOverview();
        RefreshParticipantGroupSummaries();
        RefreshParticipantsList();
        if (activePage == StudioPage.Sources)
            RefreshSourceWorkspace();
        if (activePage == StudioPage.Albums)
            RefreshAlbumWorkspace();
        if (activePage is StudioPage.Reports or StudioPage.Archive)
            RefreshReportsAndArchive();
        RefreshSyncUi();
    }

    /// <summary>
    /// Drops a preview pointer that still names a restamped album from an older
    /// title-block revision. That file is served verbatim on open - nothing
    /// revalidates it - so a corrected build went on showing the old page until
    /// some other album operation happened to regenerate it.
    /// </summary>
    private void DiscardStaleCanonicalTitleBlockPreview()
    {
        if (!state.HasOpenProject || string.IsNullOrWhiteSpace(state.ProjectPath))
            return;

        string pointer = (state.Project.PrimaryAlbum.LastPdfPath ?? "").Trim();
        if (pointer.Length == 0 ||
            !pointer.Replace('\\', '/').Contains(
                CanonicalTitleBlockCacheFolder,
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            string signature = PdfSharpAlbumWriter.ComputeCanonicalTitleBlockSignature(
                state.CreateAlbumBuildProject(reconcileLinkedProjectAssets: false));
            if (Path.GetFileNameWithoutExtension(pointer).EndsWith(
                    "-" + signature[..16],
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            state.Project.PrimaryAlbum.LastPdfPath = "";
            state.Project.PrimaryAlbum.LastPdfSha256 = "";
            state.SaveProject();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or
                InvalidDataException or InvalidOperationException)
        {
            // A pointer that cannot be validated is left alone; the album is
            // rebuilt by the normal path.
        }
    }

    private const string CanonicalTitleBlockCacheFolder = "cloud-local/titleblock/";

    private string? ResolveCurrentProjectAlbumPath()
    {
        if (!state.HasOpenProject || string.IsNullOrWhiteSpace(state.ProjectPath) ||
            string.IsNullOrWhiteSpace(state.Project.PrimaryAlbum.LastPdfPath))
        {
            return null;
        }

        try
        {
            return ProjectWorkspacePaths.ResolveInsideProject(
                state.ProjectPath,
                state.Project.PrimaryAlbum.LastPdfPath);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private string? ResolveLastReceivedCloudAlbumPath()
    {
        if (!state.HasOpenProject || string.IsNullOrWhiteSpace(state.ProjectPath))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(state.Project.Cloud.LastReceivedAlbumPdfPath))
        {
            // Backward compatibility: older mirrors used the primary album
            // pointer for the canonical Cloud cache. Keep it readable until
            // the next Cloud check records the dedicated canonical pointer.
            string? legacyPath = ResolveCurrentProjectAlbumPath();
            string cloudCacheFolder = Path.Combine(state.ResolveOutputFolder(), "cloud");
            return !string.IsNullOrWhiteSpace(state.Project.Cloud.LastReceivedAlbumRevisionId) &&
                !string.IsNullOrWhiteSpace(legacyPath) &&
                ProjectWorkspacePaths.IsInside(cloudCacheFolder, legacyPath)
                    ? legacyPath
                    : null;
        }

        try
        {
            return ProjectWorkspacePaths.ResolveInsideProject(
                state.ProjectPath,
                state.Project.Cloud.LastReceivedAlbumPdfPath);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private bool HasCurrentCloudAlbumPreview()
    {
        if (!state.HasOpenProject ||
            !state.Project.Cloud.Origin.Equals(ProjectOrigins.Cloud, StringComparison.OrdinalIgnoreCase) ||
            state.Project.Cloud.CanonicalAlbumRebuildPending ||
            string.IsNullOrWhiteSpace(state.Project.Cloud.LastReceivedAlbumRevisionId))
        {
            return false;
        }

        string? albumPath = ResolveLastReceivedCloudAlbumPath();
        string cloudCacheFolder = Path.Combine(state.ResolveOutputFolder(), "cloud");
        return CloudAlbumCacheMaintenance.IsPresent(cloudCacheFolder, albumPath);
    }

    private bool CloudMirrorNeedsFullRefresh()
    {
        if (!state.HasOpenProject || state.Project.Cloud.LastCloudRefreshedAtUtc is null)
            return true;

        ProjectCloudLink cloud = state.Project.Cloud;
        string? albumPath = ResolveCurrentProjectAlbumPath();
        string? canonicalAlbumPath = ResolveLastReceivedCloudAlbumPath();
        string cloudCacheFolder = Path.Combine(state.ResolveOutputFolder(), "cloud");
        bool legacyCloudAlbumPointer =
            string.IsNullOrWhiteSpace(cloud.LastReceivedAlbumPdfPath) &&
            !string.IsNullOrWhiteSpace(albumPath) &&
            ProjectWorkspacePaths.IsInside(cloudCacheFolder, albumPath);
        if (legacyCloudAlbumPointer ||
            (!string.IsNullOrWhiteSpace(cloud.LastReceivedAlbumRevisionId) &&
             (!CloudAlbumCacheMaintenance.IsPresent(cloudCacheFolder, canonicalAlbumPath) ||
              !HasCurrentCloudAlbumPreview())))
        {
            return true;
        }

        CompanyProfile client = state.Project.Foundation.InitiationBasis.ClientOrganizationSnapshot;
        if (!string.IsNullOrWhiteSpace(cloud.LastReceivedClientLogoKey) &&
            !CachedProjectLogoIsCurrent(
                client.LogoPath,
                cloud.LastReceivedClientLogoKey,
                cloud.LastReceivedClientLogoKey))
        {
            return true;
        }

        CompanyProfile design = state.Project.Foundation.DesignCompany.OrganizationSnapshot;
        return !string.IsNullOrWhiteSpace(cloud.LastReceivedDesignOrganizationLogoKey) &&
            !CachedProjectLogoIsCurrent(
                design.LogoPath,
                cloud.LastReceivedDesignOrganizationLogoKey,
                cloud.LastReceivedDesignOrganizationLogoKey);
    }

    private async Task<bool> TryCacheCurrentCloudAlbumPreviewAsync(
        string projectId,
        IReadOnlyList<StudioCloudAlbum>? knownAlbums = null) =>
        (await RefreshCloudAlbumPreviewAsync(projectId, knownAlbums)).HasCurrentAlbum;

    private async Task<CloudAlbumCacheRefreshResult> RefreshCloudAlbumPreviewAsync(
        string projectId,
        IReadOnlyList<StudioCloudAlbum>? knownAlbums = null,
        string preferredAlbumId = "")
    {
        if (!state.HasOpenProject ||
            string.IsNullOrWhiteSpace(state.ProjectPath) ||
            string.IsNullOrWhiteSpace(projectId) ||
            !account.IsSignedIn)
        {
            return CloudAlbumCacheRefreshResult.None;
        }

        try
        {
            IReadOnlyList<StudioCloudAlbum> albums = knownAlbums ?? await account.ListAlbumsAsync(projectId);
            StudioCloudAlbum? album = albums.FirstOrDefault(item =>
                    !string.IsNullOrWhiteSpace(preferredAlbumId) &&
                    item.AlbumId.Equals(
                        preferredAlbumId,
                        StringComparison.OrdinalIgnoreCase))
                ?? albums.FirstOrDefault(item =>
                    StudioCloudAlbumSelection.IsBuildingAlbumType(item.AlbumType))
                ?? albums.FirstOrDefault();
            StudioCloudAlbumRevision? revision = album is null
                ? null
                : CurrentCloudAlbumRevision(album);
            StudioCanonicalAlbumRebuildResolution canonicalRebuild =
                StudioCanonicalAlbumRebuildPolicy.ResolvePersisted(
                    state.Project);
            bool hasCurrentServerRevision =
                album is not null &&
                revision is not null &&
                !string.IsNullOrWhiteSpace(revision.PdfFileId) &&
                revision.PageCount > 0;
            StudioCanonicalAlbumPreviewDecision previewDecision =
                StudioCanonicalAlbumPreviewPolicy.Resolve(
                    canonicalRebuild,
                    hasCurrentServerRevision);
            if (previewDecision.IsRebuildPending &&
                previewDecision.CanDisplay)
            {
                string message =
                    StudioCanonicalAlbumRebuildPolicy.Describe(
                        canonicalRebuild) +
                    " Latest verified Cloud revision remains visible while " +
                    "the source-owning Studio completes the pending component.";
                SetStatus(message);
                RecordDiagnosticOperation(
                    StudioOperationDiagnosticLog.CreateOperationId(),
                    "cloud_album_refresh",
                    "deferred",
                    "cloud_album_rebuild_pending_preview_available",
                    message);
            }
            if (!previewDecision.CanDisplay ||
                album is null ||
                revision is null ||
                string.IsNullOrWhiteSpace(revision.PdfFileId) ||
                revision.PageCount < 1)
            {
                ClearCloudAlbumPreviewCache();
                return CloudAlbumCacheRefreshResult.None;
            }

            string outputPath = CloudAlbumPreviewPath(album, revision);
            string relativePath = ProjectWorkspacePaths.ToRelativePath(state.ProjectPath, outputPath);
            string expectedSha256 = CleanSha256(revision.PdfSha256);
            ProjectCloudLink cloud = state.Project.Cloud;
            bool trustedCache = TryGetTrustedCloudAlbumSha256(
                outputPath,
                relativePath,
                revision,
                expectedSha256,
                cloud,
                out string actualSha256);
            bool download = !File.Exists(outputPath);

            if (!download && !trustedCache)
            {
                actualSha256 = await Task.Run(() => ComputeFileSha256(outputPath));
                download = !string.IsNullOrWhiteSpace(expectedSha256) &&
                    !actualSha256.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase);
            }

            if (download)
            {
                SetStatus($"Cloud ERA album PDF татаж байна: R{revision.RevisionNumber}...");
                await account.DownloadAlbumRevisionPdfAsync(revision, outputPath);
                actualSha256 = await Task.Run(() => ComputeFileSha256(outputPath));
            }

            if (string.IsNullOrWhiteSpace(actualSha256))
                actualSha256 = await Task.Run(() => ComputeFileSha256(outputPath));
            if (!string.IsNullOrWhiteSpace(expectedSha256) &&
                !actualSha256.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Downloaded Cloud ERA album PDF hash did not match the server revision.");
            }

            ProjectCloudSyncMetadata.RecordReceivedAlbum(
                state.Project,
                revision.RevisionId,
                revision.RevisionNumber,
                actualSha256,
                relativePath);
            revision.PdfSha256 = actualSha256;
            cloud.LastSyncedAlbumSha256 = actualSha256;
            cloud.LastSyncedRevisionId = revision.RevisionId?.Trim() ?? "";
            cloud.LastServerConcurrencyToken = FirstNonEmpty(
                cloud.ServerSnapshot.ConcurrencyToken,
                cloud.LastServerConcurrencyToken);
            bool hasPendingLocalWork = cloud.PendingProjectInformation is not null ||
                ProjectCloudSyncMetadata.PendingSourcePackages(state.Project).Count > 0 ||
                ProjectCloudSyncMetadata.PendingAlbumComponents(state.Project).Count > 0 ||
                cloud.BuildingCompositionPending ||
                cloud.CanonicalTitleBlockPending;
            bool hasPendingAlbumWork =
                ProjectCloudSyncMetadata.PendingSourcePackages(state.Project).Count > 0 ||
                ProjectCloudSyncMetadata.PendingAlbumComponents(state.Project).Count > 0 ||
                cloud.BuildingCompositionPending ||
                cloud.CanonicalTitleBlockPending;
            bool usingUnionPreview = hasPendingAlbumWork &&
                TryBuildCloudUnionAlbumPreview(outputPath, revision, out _);
            if (!usingUnionPreview)
                _ = PointPrimaryAlbumAtCanonical(outputPath, revision);
            if (!hasPendingLocalWork &&
                !cloud.SyncStatus.Equals(ProjectSyncStatuses.Conflict, StringComparison.OrdinalIgnoreCase))
            {
                cloud.SyncStatus = ProjectSyncStatuses.Synced;
                cloud.LastSyncError = "";
                if (string.IsNullOrWhiteSpace(cloud.LastSyncNote))
                    cloud.LastSyncNote = $"Cloud ERA album R{revision.RevisionNumber} preview cached locally.";
            }

            _ = CloudAlbumCacheMaintenance.Cleanup(
                Path.Combine(state.ResolveOutputFolder(), "cloud"),
                outputPath);
            state.SaveProject();
            if (activePage == StudioPage.Albums)
                RefreshAlbumWorkspace(selectItemKey: selectedAlbumWorkspaceKey);
            RefreshSyncUi();
            return new CloudAlbumCacheRefreshResult(
                true,
                download,
                revision.RevisionId?.Trim() ?? "",
                revision.RevisionNumber,
                actualSha256);
        }
        catch (Exception exception) when (
            exception is StudioAccountException or
                HttpRequestException or
                IOException or
                UnauthorizedAccessException or
                InvalidDataException or
                TaskCanceledException)
        {
            SetStatus("Cloud ERA album PDF cache алдаа: " + exception.Message);
            return CloudAlbumCacheRefreshResult.Failed(
                $"{exception.GetType().Name}: {exception.Message}");
        }
    }

    private static bool TryGetTrustedCloudAlbumSha256(
        string outputPath,
        string relativePath,
        StudioCloudAlbumRevision revision,
        string expectedSha256,
        ProjectCloudLink cloud,
        out string actualSha256)
    {
        actualSha256 = "";
        if (!File.Exists(outputPath) ||
            !cloud.LastReceivedAlbumPdfPath.Equals(relativePath, StringComparison.OrdinalIgnoreCase) ||
            !cloud.LastReceivedAlbumRevisionId.Equals(
                revision.RevisionId,
                StringComparison.OrdinalIgnoreCase) ||
            cloud.LastReceivedAlbumRevisionNumber != revision.RevisionNumber)
        {
            return false;
        }

        string receivedSha256 = CleanSha256(cloud.LastReceivedAlbumSha256);
        if (!string.IsNullOrWhiteSpace(expectedSha256))
        {
            if (!receivedSha256.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            actualSha256 = expectedSha256;
            return true;
        }

        if (string.IsNullOrWhiteSpace(receivedSha256))
            return false;

        actualSha256 = receivedSha256;
        return true;
    }

    private void ClearCloudAlbumPreviewCache()
    {
        if (!state.HasOpenProject || string.IsNullOrWhiteSpace(state.ProjectPath))
            return;

        string cacheFolder = Path.Combine(state.ResolveOutputFolder(), "cloud");
        string localPreviewFolder = Path.Combine(state.ResolveOutputFolder(), "cloud-local");
        string? currentPath = ResolveCurrentProjectAlbumPath();
        bool currentAlbumUsesCloudCache = !string.IsNullOrWhiteSpace(currentPath) &&
            (ProjectWorkspacePaths.IsInside(cacheFolder, currentPath) ||
             ProjectWorkspacePaths.IsInside(localPreviewFolder, currentPath));
        bool metadataChanged = currentAlbumUsesCloudCache ||
            !string.IsNullOrWhiteSpace(state.Project.Cloud.LastReceivedAlbumRevisionId) ||
            state.Project.Cloud.LastReceivedAlbumRevisionNumber > 0 ||
            !string.IsNullOrWhiteSpace(state.Project.Cloud.LastReceivedAlbumSha256) ||
            !string.IsNullOrWhiteSpace(state.Project.Cloud.LastReceivedAlbumPdfPath);
        if (currentAlbumUsesCloudCache)
        {
            ProjectAlbumRecord album = state.Project.PrimaryAlbum;
            album.LastPdfPath = "";
            album.LastPdfSha256 = "";
            album.LastPageCount = 0;
            album.LastPageSizeSummary = "";
            lastAlbumPath = null;
        }

        ProjectCloudSyncMetadata.ClearReceivedAlbum(state.Project);
        int cleanedFiles = CloudAlbumCacheMaintenance.Cleanup(cacheFolder, keepPdfPath: null);
        cleanedFiles += CloudAlbumCacheMaintenance.Cleanup(localPreviewFolder, keepPdfPath: null);
        if (metadataChanged || cleanedFiles > 0)
            state.SaveProject();
        if (activePage == StudioPage.Albums)
            RefreshAlbumWorkspace(selectItemKey: selectedAlbumWorkspaceKey);
    }

    private void CleanupCurrentCloudAlbumCache()
    {
        if (!state.HasOpenProject)
            return;
        string cacheFolder = Path.Combine(state.ResolveOutputFolder(), "cloud");
        string localPreviewFolder = Path.Combine(state.ResolveOutputFolder(), "cloud-local");
        string? canonical = ResolveLastReceivedCloudAlbumPath();
        string? keepCanonical = !string.IsNullOrWhiteSpace(canonical) &&
            File.Exists(canonical) &&
            ProjectWorkspacePaths.IsInside(cacheFolder, canonical)
                ? canonical
                : null;
        string? current = ResolveCurrentProjectAlbumPath();
        string? keepLocalPreview = !string.IsNullOrWhiteSpace(current) &&
            File.Exists(current) &&
            ProjectWorkspacePaths.IsInside(localPreviewFolder, current)
                ? current
                : null;
        CloudAlbumCacheMaintenance.Cleanup(cacheFolder, keepCanonical);
        CloudAlbumCacheMaintenance.Cleanup(localPreviewFolder, keepLocalPreview);
    }

    private sealed record CloudAlbumCacheRefreshResult(
        bool HasCurrentAlbum,
        bool Downloaded,
        string RevisionId,
        int RevisionNumber,
        string Sha256,
        string FailureReason = "")
    {
        public static CloudAlbumCacheRefreshResult None { get; } = new(false, false, "", 0, "");

        /// <summary>
        /// Why the refresh produced nothing. Without it the caller could only report that the
        /// album "could not be downloaded and verified", which describes the outcome and none
        /// of the cause - the reason was going to the status line and no further.
        /// </summary>
        public static CloudAlbumCacheRefreshResult Failed(string reason) =>
            new(false, false, "", 0, "", reason);
    }

    private string CloudAlbumPreviewPath(StudioCloudAlbum album, StudioCloudAlbumRevision revision)
    {
        string revisionId = revision.RevisionId?.Trim() ?? "";
        string revisionSegment = string.IsNullOrWhiteSpace(revisionId)
            ? revision.RevisionNumber.ToString()
            : revisionId[..Math.Min(8, revisionId.Length)];
        return Path.Combine(
            state.ResolveOutputFolder(),
            "cloud",
            // Named by Studio's own album, not the server record's title: the
            // server created every album as «…загвар зургийн цомог», so a
            // working-drawing album was saved under the concept album's name
            // (Batnasan, 2026-10-20).
            $"{SafeFileName(FirstNonEmptyTitle(state.Project.PrimaryAlbum.Title, album.Title))}-R{revision.RevisionNumber}-{SafeFileName(revisionSegment)}.pdf");
    }

    private static string FirstNonEmptyTitle(string? studioTitle, string? serverTitle) =>
        string.IsNullOrWhiteSpace(studioTitle) ? serverTitle?.Trim() ?? "" : studioTitle.Trim();

    private static StudioCloudAlbumRevision? CurrentCloudAlbumRevision(StudioCloudAlbum album) =>
        album.Revisions.FirstOrDefault(item =>
                item.RevisionId.Equals(album.CurrentRevisionId, StringComparison.OrdinalIgnoreCase))
            ?? album.Revisions.OrderByDescending(item => item.RevisionNumber).FirstOrDefault();

    private static string ComputeFileSha256(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static string CleanSha256(string? value) => value?.Trim().ToLowerInvariant() ?? "";

    private void BindFoundationFieldsToUi()
    {
        if (!state.HasOpenProject)
            return;

        ProjectWorkspace project = state.Project;
        ProjectInitiationBasis basis = project.Foundation.InitiationBasis;
        PlanningTaskInformation atd = project.Foundation.PlanningTask;
        projectNameBox.Text = project.Name;
        projectCodeBox.Text = project.Code;
        generalDesignCipherBox.Text = project.Identity.GeneralDesignCipher;
        technicalDesignCipherBox.Text = project.Identity.TechnicalDesignCipher;
        sheetDatePicker.SelectedDate = project.Identity.SheetDateUtc?.ToLocalTime().Date;
        IStudioProjectTypeDefinition selectedType = StudioProjectTypeRegistry.Resolve(project.Identity.ProjectType);
        projectTypeBox.SelectedItem = selectedType;
        RefreshExistingProjectStageOptions(project.Identity.StageCode);
        cornerTableBox.SelectedItem =
            ProjectCornerTableChoices.Resolve(project.AlbumStyle.CornerTable);
        RefreshCornerTableHint();
        basisSourceBox.Text = basis.SourceType;
        requestNumberBox.Text = basis.RequestNumber;
        SelectClientType(ProjectClientTypes.ResolveStoredType(
            basis.ClientType,
            basis.ClientOrganizationSnapshot));
        clientNameBox.Text = basis.ClientName;
        clientEmailBox.Text = basis.ClientEmail;
        clientRepresentativePositionBox.Text = basis.ClientRepresentativePosition;
        clientRepresentativeNameBox.Text = basis.ClientRepresentativeName;
        pendingClientLogoPath = "";
        clientLogoRemovalPending = false;
        RefreshClientLogoEditor();
        siteAddressBox.Text = basis.SiteAddress;
        RefreshComposedSiteAddress();
        BindSiteLocationEditor();
        landReferenceBox.Text = basis.LandReference;
        basisSourceOrganizationBox.Text = basis.SourceOrganizationName;
        basisSummaryBox.Text = basis.Summary;
        atdNumberBox.Text = atd.AtdNumber;
        atdAuthorityBox.Text = atd.IssuingAuthorityName;
        atdStatusBox.Text = atd.Status;
        atdSummaryBox.Text = atd.Summary;
        BindAtdDocumentsFromProject();
        BindConceptApprovalEditor();
    }

    private void RefreshExistingProjectStageOptions(string? preferredStage = null)
    {
        IStudioProjectTypeDefinition type = projectTypeBox.SelectedItem as IStudioProjectTypeDefinition
            ?? StudioProjectTypeRegistry.All[0];
        StudioProjectStageDefinition[] stages = type.Stages.Where(item => item.EnabledForNewProject).ToArray();
        projectStageBox.ItemsSource = stages;
        projectStageBox.DisplayMemberPath = nameof(StudioProjectStageDefinition.Label);
        projectStageBox.SelectedItem = stages.FirstOrDefault(item =>
                item.Id.Equals(preferredStage ?? "", StringComparison.OrdinalIgnoreCase))
            ?? stages.FirstOrDefault();
    }

    private void CollectUiToProject()
    {
        var project = state.Project;
        project.Identity.Name = projectNameBox.Text.Trim();
        project.Identity.Code = projectCodeBox.Text.Trim();
        project.Identity.Description = basisSummaryBox.Text;
        ApplySelectedProjectClassification();
        var basis = project.Foundation.InitiationBasis;
        // One implementation, because the two save paths must not drift.
        _ = ApplySelectedCornerTable();
        basis.SourceType = basisSourceBox.Text.Trim();
        basis.RequestNumber = requestNumberBox.Text.Trim();
        basis.ClientType = ProjectClientTypes.Recognize(SelectedClientType);
        basis.ClientName = clientNameBox.Text.Trim();
        basis.ClientEmail = clientEmailBox.Text.Trim();
        basis.ClientRepresentativePosition = ProjectClientTypes.UsesLogo(basis.ClientType)
            ? clientRepresentativePositionBox.Text.Trim()
            : "";
        basis.ClientRepresentativeName = ProjectClientTypes.UsesLogo(basis.ClientType)
            ? clientRepresentativeNameBox.Text.Trim()
            : "";
        basis.ClientOrganizationSnapshot.Name = basis.ClientName;
        basis.ClientOrganizationSnapshot.DisplayName = basis.ClientName;
        basis.SiteAddress = siteAddressBox.Text.Trim();
        _ = ApplySelectedIdentityDetails();
        basis.LandReference = landReferenceBox.Text.Trim();
        basis.SourceOrganizationName = basisSourceOrganizationBox.Text.Trim();
        basis.Summary = basisSummaryBox.Text;

        var atd = project.Foundation.PlanningTask;
        atd.AtdNumber = atdNumberBox.Text.Trim();
        atd.IssuingAuthorityName = atdAuthorityBox.Text.Trim();
        atd.Status = atdStatusBox.Text.Trim();
        atd.Summary = atdSummaryBox.Text;
        ApplyAtdDocumentDrafts();

        state.Album.Title = string.IsNullOrWhiteSpace(albumTitleBox.Text)
            ? "Барилга архитектурын загвар зургийн альбум"
            : albumTitleBox.Text.Trim();
    }

    private void RefreshFoundationEditUi()
    {
        bool hasProject = state.HasOpenProject;
        bool canEdit = hasProject && CanEditProjectInformation();
        bool editing = foundationEditMode && canEdit;
        bool fieldsEditable = editing && !foundationSaveInProgress;
        // Keep a first-stage project repairable even when a wrong initial
        // classification already caused source/building metadata to be added.
        bool classificationEditable = fieldsEditable &&
            state.Project.Stages.Count <= 1;
        bool linked = hasProject && state.Project.Cloud.Origin.Equals(
            ProjectOrigins.Cloud,
            StringComparison.OrdinalIgnoreCase);

        ApplyFoundationPresentation(editing);
        foundationEditButton.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        foundationSaveButton.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        foundationCancelButton.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        participantsEditButton.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        participantsSaveButton.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        participantsCancelButton.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        foundationEditButton.IsEnabled = canEdit && !foundationSaveInProgress;
        foundationSaveButton.IsEnabled = fieldsEditable;
        foundationCancelButton.IsEnabled = editing && !foundationSaveInProgress;
        participantsEditButton.IsEnabled = canEdit && !foundationSaveInProgress;
        participantsSaveButton.IsEnabled = fieldsEditable;
        participantsCancelButton.IsEnabled = editing && !foundationSaveInProgress;
        foundationEditButton.ToolTip = !hasProject
            ? "Төсөл нээгээгүй байна"
            : !canEdit
                ? "Таны project role төслийн мэдээлэл засварлах эрхгүй байна"
                : "Төслийн мэдээллийг засварлах";
        participantsEditButton.ToolTip = !hasProject
            ? "Төсөл нээгээгүй байна"
            : !canEdit
                ? "Таны project role төслийн оролцогчдын мэдээлэл засварлах эрхгүй байна"
                : "Захиалагчийн төлөөлөгч болон баталгаажуулалтын оролцогчдыг засварлах";

        foreach (var box in new[]
                 {
                     projectNameBox,
                     projectCodeBox,
                     generalDesignCipherBox,
                     technicalDesignCipherBox,
                     basisSourceBox,
                     requestNumberBox,
                     clientNameBox,
                     clientEmailBox,
                     siteAddressBox,
                     landReferenceBox,
                     basisSourceOrganizationBox,
                     basisSummaryBox,
                     atdNumberBox,
                     atdAuthorityBox,
                     atdStatusBox,
                     atdSummaryBox,
                 })
        {
            box.IsReadOnly = !fieldsEditable;
        }

        // The project code is Studio's own number. The corner table's «ЕГ шифр»
        // has its own field now - it is issued outside Studio and must not be
        // stood in for by anything Studio generates.
        projectCodeBox.ToolTip = fieldsEditable
            ? "Studio-гийн дотоод дугаар. Албан ёсны ЕГ шифрийг доор тусад нь бичнэ."
            : null;
        generalDesignCipherBox.IsReadOnly = !fieldsEditable;
        technicalDesignCipherBox.IsReadOnly = !fieldsEditable;
        sheetDatePicker.IsEnabled = fieldsEditable;
        generalDesignCipherBox.ToolTip = "Ажлын зургийн булангийн хүснэгтэд хэвлэгдэнэ. Хоосон бол нүд хоосон үлдэнэ.";
        technicalDesignCipherBox.ToolTip = generalDesignCipherBox.ToolTip;
        sheetDatePicker.ToolTip = "Хуудсан дээр хэвлэгдэх огноо. Файлын огноо биш, дахин үүсгэхэд өөрчлөгдөхгүй.";
        cornerTableBox.IsEnabled = fieldsEditable;
        projectTypeBox.IsEnabled = classificationEditable;
        projectStageBox.IsEnabled = classificationEditable;
        string classificationTip = classificationEditable
            ? "Эх үүсвэргүй, эхний үе шатандаа байгаа төслийн төрөл болон үе шатыг сольж болно."
            : "Эх үүсвэр нэмэгдсэн эсвэл дараагийн үе шат үүссэн тул төслийн төрлийг солих боломжгүй.";
        projectTypeBox.ToolTip = classificationTip;
        projectStageBox.ToolTip = classificationTip;
        landReferenceBox.IsReadOnly = !fieldsEditable || linked;
        landReferenceBox.ToolTip = linked
            ? "Газрын мэдээлэл Cloud ERA дахь эрх бүхий эх сурвалжаас шинэчлэгдэнэ."
            : null;
        atdAddDocumentsButton.IsEnabled = fieldsEditable;
        atdRemoveDocumentButton.IsEnabled = fieldsEditable && atdDocumentsList.SelectedItem is not null;
        clientTypeBox.IsEnabled = fieldsEditable;
        RefreshClientLogoEditor();
        RefreshConceptApprovalEditorUi();
    }

    private void RefreshCloudLinkText()
    {
        var project = state.Project;
        var cloud = project.Cloud;
        cloudLinkText.Foreground = StudioTheme.MutedTextBrush;
        cloudLinkText.Text = string.Equals(cloud.Origin, ProjectOrigins.Cloud, StringComparison.OrdinalIgnoreCase)
            ? $"{cloud.SyncStatus}  |  {cloud.ServerUrl}  |  ProjectId: {cloud.ServerProjectId}"
            : $"{project.Creation.Channel}  |  " +
              ProjectCreatorLabel(project.Creation.InitiatorType, project.Creation.InitiatorOrganizationName);
    }

    private void RefreshParticipantGroupSummaries()
    {
        if (!state.HasOpenProject)
        {
            clientParticipantsSummaryText.Text = "Төсөл нээгээгүй байна.";
            designParticipantsSummaryText.Text = "Төсөл нээгээгүй байна.";
            return;
        }

        ProjectInitiationBasis basis = state.Project.Foundation.InitiationBasis;
        clientParticipantsSummaryText.Text =
            $"{ProjectClientTypes.DisplayName(basis.ClientType)} · {ValueOrDash(basis.ClientName)}";

        CompanyProfile company = state.Project.Foundation.DesignCompany.OrganizationSnapshot;
        designParticipantsSummaryText.Text =
            $"Зураг төсөл боловсруулагч байгууллага · {ValueOrDash(CompanyDisplayName(company))}\n" +
            ProjectCompanyAssignmentDescription(state.Project);
    }

    private void ApplySelectedProjectClassification()
    {
        if (projectTypeBox.SelectedItem is not IStudioProjectTypeDefinition type ||
            projectStageBox.SelectedItem is not StudioProjectStageDefinition stage)
            return;
        ProjectWorkspace project = state.Project;
        project.Identity.ProjectType = type.Id;
        project.Identity.StageCode = stage.Id;
        project.Identity.StageName = stage.Label;
        ProjectStageInstance current = ProjectStageLifecycle.EnsureLegacyStage(project);
        current.StageType = stage.Id;
        current.StageName = stage.Label;
        state.RefreshAlbumTemplateForProjectClassification();
    }

    private void RefreshParticipantsList(bool refreshCloud = false)
    {
        BindParticipantRows(ActiveProjectMemberRows());
        RefreshProjectArchitectUi();
        RefreshTeamActionUi();
        if (refreshCloud && account.IsSignedIn &&
            state.Project.Cloud.Origin.Equals(ProjectOrigins.Cloud, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(state.Project.Cloud.ServerProjectId))
        {
            _ = RefreshProjectTeamAsync();
        }
    }

    private void ConfigureParticipantsList()
    {
        ConfigureMemberList(participantsList);
    }

    private static void ConfigureMemberList(ListView list)
    {
        if (list.View is not null)
        {
            return;
        }
        var view = new GridView();
        view.Columns.Add(new GridViewColumn { Header = "Нэр", Width = 250, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(MemberRow.Name)) });
        view.Columns.Add(new GridViewColumn { Header = "Үүрэг", Width = 250, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(MemberRow.Roles)) });
        view.Columns.Add(new GridViewColumn { Header = "И-мэйл", Width = 260, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(MemberRow.Email)) });
        view.Columns.Add(new GridViewColumn { Header = "Төлөв", Width = 170, DisplayMemberBinding = new System.Windows.Data.Binding(nameof(MemberRow.Status)) });
        list.View = view;
    }

    private void RefreshReportsAndArchive()
    {
        reportsList.ItemsSource = state.Project.Deliverables.Reports
            .Select(report => new ReportRow(report.Type, report.Title, report.Status, report.Version))
            .ToList();
        archiveList.ItemsSource = state.Project.Archive.Items
            .Select(item => new ArchiveRow(item.Type, item.Title, item.Status, item.ArchivedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm")))
            .ToList();
    }

    private void OnAssetSourcesChanged()
    {
        if (!state.HasOpenProject)
            return;
        if (suppressAutomaticAlbumRebuild)
            return;
        if (syncPreparationInProgress || syncInProgress)
        {
            assetSourceChangePendingDuringSync = true;
            return;
        }
        try
        {
            ProjectAssetSourceReconciliationResult assetResult =
                state.ReconcileProjectAssetSources();
            CityGenProjectSiteReconciliationResult siteResult =
                state.ReconcileCityGenProjectSite();
            if (assetResult.Changed)
            {
                string brokenLinks = assetResult.BrokenLinkCount > 0
                    ? $" {assetResult.BrokenLinkCount} зургийн эх файлтай холбоо тасарсан " +
                      "(зураг нь төсөлд хэвээр)."
                    : "";
                SetStatus(
                    $"Холбосон физик эх үүсвэр шинэчлэгдлээ: " +
                    $"{assetResult.UpdatedDocumentCount + assetResult.RestoredDocumentCount} баримт, " +
                    $"{assetResult.UpdatedVisualizationCount + assetResult.RestoredVisualizationCount} зураг; " +
                    $"{assetResult.MissingDocumentCount + assetResult.MissingVisualizationCount} файл олдсонгүй." +
                    brokenLinks);
            }
            else if (siteResult.Changed)
                SetStatus(siteResult.Message);
        }
        catch (Exception exception)
        {
            SetStatus($"CityGen төслийн талбай шинэчлэхэд алдаа: {exception.Message}");
            return;
        }
        if (autoRebuildCheck.IsChecked == true)
        {
            SetStatus("Холбосон PDF/зураг өөрчлөгдлөө. Альбумыг шинэчилж байна...");
        }
        else
        {
            SetStatus("Холбосон PDF/зураг өөрчлөгдсөн байна. Төслийн үүлэн товчийг дарна уу.");
        }
    }

    /// <summary>Whether a library refresh is already queued or running.</summary>
    private bool libraryRefreshPending;

    /// <summary>
    /// Whether the library changed again while a refresh was running, so one
    /// more pass is owed.
    /// </summary>
    private bool libraryChangedDuringRefresh;

    /// <summary>
    /// Asks for ONE refresh, however many changes arrive.
    ///
    /// 🔴 THE UNBOUNDED QUEUE WAS THE HANG. Raised from whatever thread absorbed
    /// the package, so the latch is set on the UI thread inside the posted work
    /// rather than here - two watcher threads finishing at once must not both
    /// see «nothing pending» and both post.
    /// </summary>
    private void QueueLibraryRefresh() =>
        dispatcher.BeginInvoke(new Action(() =>
        {
            if (libraryRefreshPending)
            {
                // A refresh is already queued or running. Its own pass will pick
                // up whatever this change added; if it is mid-flight, this flag
                // buys the one extra pass that keeps the screen current.
                libraryChangedDuringRefresh = true;
                return;
            }

            libraryRefreshPending = true;
            try
            {
                do
                {
                    libraryChangedDuringRefresh = false;
                    OnLibraryChanged();
                }
                while (libraryChangedDuringRefresh);
            }
            finally
            {
                libraryRefreshPending = false;
            }
        }));

    private void OnLibraryChanged()
    {
        if (!state.HasOpenProject)
        {
            return;
        }
        if (activePage == StudioPage.Sources)
            RefreshSourceWorkspace();
        if (activePage == StudioPage.Albums)
            RefreshAlbumWorkspace();
        if (suppressAutomaticAlbumRebuild ||
            syncPreparationInProgress ||
            syncInProgress)
            return;
        if (autoRebuildCheck.IsChecked == true)
        {
        }
    }

    private void OnPackageProcessed(SheetPackageLoadResult result)
    {
        if (syncPreparationInProgress || syncInProgress)
        {
            deferredPackageResults.Add(result);
            return;
        }

        ApplyPackageProcessed(result);
    }

    private void FlushDeferredPackageResults()
    {
        if (deferredPackageResults.Count == 0)
            return;

        SheetPackageLoadResult[] pending = [.. deferredPackageResults];
        deferredPackageResults.Clear();
        if (!state.HasOpenProject)
            return;

        foreach (SheetPackageLoadResult result in pending)
            ApplyPackageProcessed(result);
    }

    private void ApplyPackageProcessed(SheetPackageLoadResult result)
    {
        PackageRecordResult? recorded = null;
        try
        {
            recorded = state.RecordPackageReceived(result);
        }
        catch (Exception exception)
        {
            SetStatus($"Багц хүлээн авсан боловч source төлөв хадгалагдсангүй: {exception.Message}");
            return;
        }

        if (recorded is not null)
        {
            if (activePage == StudioPage.Sources)
                RefreshSourceWorkspace(recorded.SourceId);
            if (activePage == StudioPage.Albums)
                RefreshAlbumWorkspace();
            // Portfolio pages arrive in the same package as album sheets, so the
            // portfolio has to be told too - otherwise a user watching that page
            // sees nothing happen and has to leave and come back.
            if (recorded.BroughtPortfolioPages)
            {
                if (activePage == StudioPage.Portfolio)
                    RefreshPortfolio();
                SetStatus(DescribePortfolioArrival(recorded));
            }
            RefreshSyncUi();

            // SheetLibrary.Changed fires while the package is being absorbed,
            // before RecordPackageReceived has reconciled its source pages into
            // the project album. Restart from this authoritative point so an
            // automatic build cannot finish against the old page set and then
            // wait indefinitely for a manual Cloud Sync.
            if (autoRebuildCheck.IsChecked == true &&
                !suppressAutomaticAlbumRebuild &&
                !syncPreparationInProgress &&
                !syncInProgress)
            {
            }
        }
        else if (result.IsLossless)
        {
            string reason = string.IsNullOrWhiteSpace(state.LastPackageRefusal)
                ? "Энэ төсөлд хамаарахгүй байна."
                : state.LastPackageRefusal;
            SetStatus(
                $"Багц хүлээж аваагүй ({Path.GetFileName(result.ManifestPath)}): {reason}");
            return;
        }
        if (!result.IsLossless)
        {
            SetStatus($"Rejected package: {Path.GetFileName(result.ManifestPath)} - {string.Join("; ", result.Issues.Take(2))}");
        }
        else if (result.Manifest!.PackageScope == SheetPackageScope.FullSnapshot)
        {
            SetStatus($"Source-ийн бүтэн snapshot хүлээн авлаа: {result.Manifest.Sheets.Count} sheet" +
                (recorded?.RemovedAlbumPageCount > 0
                    ? $", альбумаас {recorded.RemovedAlbumPageCount} устсан хуудас хасагдлаа"
                    : ""));
        }
        else
        {
            SetStatus($"Source-ийн өөрчлөлт хүлээн авлаа: {Path.GetFileName(result.ManifestPath)} ({result.Manifest.Sheets.Count} sheet)");
        }

        // A sheet that duplicates a page Studio composes is kept out of the
        // album, and saying so is the whole point: the bug this replaced was
        // two covers in one album, found by whoever printed it. Reported after
        // the arrival line so it is the last thing left on screen.
        if (recorded?.StudioComposedPagesSkipped is { Count: > 0 })
        {
            SetStatus(string.Join(" ", recorded.StudioComposedPagesSkipped));
        }
    }

    private static StackPanel FoundationForm() => new()
    {
        Margin = new Thickness(14),
        MaxWidth = 900,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    private static TextBox MultilineBox() => new()
    {
        AcceptsReturn = true,
        MinHeight = 88,
        TextWrapping = TextWrapping.Wrap,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };

    private static string SafeFileName(string name)
    {
        var cleaned = string.IsNullOrWhiteSpace(name) ? "album" : name.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            cleaned = cleaned.Replace(invalid, '_');
        }
        return cleaned;
    }

    private static string ValueOrDash(string value) => string.IsNullOrWhiteSpace(value) ? "-" : value;

    private static string FirstNonEmpty(string? primary, string? fallback) =>
        !string.IsNullOrWhiteSpace(primary)
            ? primary.Trim()
            : fallback?.Trim() ?? "";

    private static string ProjectCreatorLabel(string initiatorType, string organization)
    {
        var typeLabel = initiatorType switch
        {
            ProjectInitiatorTypes.GovernmentAuthority => "Төрийн байгууллага",
            ProjectInitiatorTypes.DesignOrganization => "Зураг төслийн байгууллага",
            _ => "Тодорхойгүй",
        };
        return string.IsNullOrWhiteSpace(organization)
            ? typeLabel
            : $"{typeLabel}: {organization}";
    }

    private static string ProjectConnectionLabel(ProjectCatalogItem project)
    {
        var channel = string.Equals(project.Origin, ProjectOrigins.Cloud, StringComparison.OrdinalIgnoreCase)
            ? "Cloud"
            : project.CreationChannel;
        return $"{channel} · {project.SyncStatus}";
    }

    private string BeginDiagnosticOperation(
        string operation,
        string reasonCode,
        string message)
    {
        string operationId = StudioOperationDiagnosticLog.CreateOperationId();
        operationDiagnosticIdentities[operationId] = new StudioOperationDiagnosticIdentity(
            state.HasOpenProject
                ? FirstNonEmpty(
                    state.Project.Cloud.ServerProjectId,
                    state.Project.ProjectId)
                : "",
            account.Current?.Email ?? "",
            StudioDeviceIdentity.Fingerprint);
        RecordDiagnosticOperation(
            operationId,
            operation,
            "started",
            reasonCode,
            message);
        return operationId;
    }

    private void SetOperationStatus(
        string operationId,
        string operation,
        string outcome,
        string reasonCode,
        string message,
        Exception? exception = null)
    {
        string displayMessage = AppendSafeCloudErrorDetails(message, exception);
        if (outcome is "blocked" or "conflict" or "error" or "cancelled")
        {
            string shortOperationId = operationId[..Math.Min(8, operationId.Length)];
            string serverTraceId = (exception as StudioAccountException)?.TraceId ?? "";
            string correlation = string.IsNullOrWhiteSpace(serverTraceId)
                ? $"reason: {reasonCode}; operation: {shortOperationId}"
                : $"reason: {reasonCode}; operation: {shortOperationId}; server: {serverTraceId}";
            displayMessage += $" [{correlation}]";
        }

        SetStatus(displayMessage);
        PersistCloudSyncFailure(operation, outcome, displayMessage);
        RecordDiagnosticOperation(
            operationId,
            operation,
            outcome,
            reasonCode,
            displayMessage,
            exception);
    }

    /// <summary>
    /// Keeps a failed or blocked cloud sync's sentence in the project.
    /// </summary>
    /// <remarks>
    /// 🔴 ERIN STOOD AT «Pending» FOR TWO MONTHS WITH lastSyncError EMPTY. Every
    /// refusal reached the status line and the operation log and nothing else;
    /// the line is overwritten by the next message and the log is not read by
    /// anyone looking at the project. A cancellation is the person's own choice
    /// and is not kept.
    /// </remarks>
    private void PersistCloudSyncFailure(string operation, string outcome, string displayMessage)
    {
        if (!string.Equals(operation, "cloud_sync", StringComparison.Ordinal) ||
            outcome is not ("blocked" or "conflict" or "error") ||
            !state.HasOpenProject)
        {
            return;
        }

        try
        {
            state.Project.Cloud.LastSyncError = displayMessage;
            state.SaveProject();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // The status line still carries it; a project that cannot be saved
            // has a louder problem than this sentence.
        }
    }

    private void RecordDiagnosticOperation(
        string operationId,
        string operation,
        string outcome,
        string reasonCode,
        string message,
        Exception? exception = null)
    {
        StudioAccountException? accountException = exception as StudioAccountException;
        IReadOnlyDictionary<string, string[]>? diagnosticDetails =
            BuildOperationExceptionDetails(exception, accountException?.FieldErrors);
        StudioOperationDiagnosticIdentity identity =
            operationDiagnosticIdentities.TryGetValue(operationId, out StudioOperationDiagnosticIdentity? existing)
                ? existing
                : new StudioOperationDiagnosticIdentity(
                    state.HasOpenProject
                        ? FirstNonEmpty(
                            state.Project.Cloud.ServerProjectId,
                            state.Project.ProjectId)
                        : "",
                    account.Current?.Email ?? "",
                    StudioDeviceIdentity.Fingerprint);
        _ = operationDiagnosticLog.TryWrite(
            new StudioOperationDiagnosticEvent(
                operationId,
                operation,
                outcome,
                reasonCode,
                message,
                identity.ProjectId,
                identity.Account,
                identity.Device,
                accountException?.TraceId ?? "",
                diagnosticDetails));
        if (outcome is "blocked" or "conflict" or "error" or "cancelled" or "completed")
            operationDiagnosticIdentities.Remove(operationId);
    }

    /// <summary>
    /// One «album_review» row per build for the Twin (StudioAlbumReviewLogRow).
    /// </summary>
    private void RecordAlbumReview(IEnumerable<string> buildWarnings)
    {
        StudioAlbumReviewLogRow row = StudioAlbumReviewLogRow.From(buildWarnings);
        _ = operationDiagnosticLog.TryWrite(
            new StudioOperationDiagnosticEvent(
                StudioOperationDiagnosticLog.CreateOperationId(),
                StudioAlbumReviewLogRow.Operation,
                row.Outcome,
                row.ReasonCode,
                row.Message,
                state.HasOpenProject
                    ? FirstNonEmpty(state.Project.Cloud.ServerProjectId, state.Project.ProjectId)
                    : "",
                account.Current?.Email ?? "",
                StudioDeviceIdentity.Fingerprint,
                "",
                row.Details));
    }

    private static IReadOnlyDictionary<string, string[]>? BuildOperationExceptionDetails(
        Exception? exception,
        IReadOnlyDictionary<string, string[]>? fieldErrors)
    {
        var details = fieldErrors is null
            ? new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            : fieldErrors.ToDictionary(
                pair => pair.Key,
                pair => pair.Value,
                StringComparer.OrdinalIgnoreCase);
        if (exception is null)
            return details.Count == 0 ? null : details;

        Exception root = exception;
        while (root.InnerException is not null)
            root = root.InnerException;
        details["exceptionType"] = [exception.GetType().FullName ?? exception.GetType().Name];
        details["innerExceptionType"] = [root.GetType().FullName ?? root.GetType().Name];
        details["targetSite"] = [exception.TargetSite?.ToString() ?? ""];
        details["innerTargetSite"] = [root.TargetSite?.ToString() ?? ""];
        details["stackTrace"] = [exception.ToString()];
        return details;
    }

    private static string AppendSafeCloudErrorDetails(
        string message,
        Exception? exception)
    {
        string details = exception is StudioAccountException accountException
            ? StudioCloudErrorDetails.SafeSummary(accountException.FieldErrors)
            : "";
        return string.IsNullOrWhiteSpace(details)
            ? message
            : $"{message} ({details})";
    }

    private static string DiagnosticReasonCode(
        Exception exception,
        string fallback) =>
        StudioCloudDiagnosticReasonCode.Resolve(exception, fallback);

    private void OpenOperationDiagnosticLogFolder()
    {
        try
        {
            Directory.CreateDirectory(operationDiagnosticLog.LogDirectory);
            _ = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo
                {
                    FileName = operationDiagnosticLog.LogDirectory,
                    UseShellExecute = true,
                });
            SetStatus($"Үйлдлийн логийн хавтас нээгдлээ: {operationDiagnosticLog.LogDirectory}");
        }
        catch (Exception exception) when (
            exception is IOException or
                UnauthorizedAccessException or
                InvalidOperationException or
                System.ComponentModel.Win32Exception)
        {
            SetStatus("Үйлдлийн логийн хавтас нээж чадсангүй: " + exception.Message);
        }
    }

    private void SetStatus(string message)
    {
        statusText.Text = message;
        // A detail tooltip belongs to the line it was written for.
        statusText.ToolTip = null;
    }

    private sealed record StudioOperationDiagnosticIdentity(
        string ProjectId,
        string Account,
        string Device);

    private sealed class ProjectRow : INotifyPropertyChanged
    {
        private ImageSource? thumbnailSource;

        public ProjectRow(
            string code,
            string name,
            string stage,
            string creator,
            string company,
            string connection,
            string path,
            bool isLegacy,
            string serverProjectId,
            bool isCloudOnly,
            bool currentUserIsCreator,
            IReadOnlyList<string> currentUserScopes)
        {
            Code = code;
            Name = name;
            Stage = stage;
            Creator = creator;
            Company = company;
            Connection = connection;
            Path = path;
            IsLegacy = isLegacy;
            ServerProjectId = serverProjectId;
            IsCloudOnly = isCloudOnly;
            CurrentUserIsCreator = currentUserIsCreator;
            CurrentUserScopes = currentUserScopes.ToArray();
        }

        public string Code { get; }
        public string Name { get; }
        public string Stage { get; }
        /// <summary>When the project last moved, so a home page can lead with it.</summary>
        public DateTimeOffset UpdatedAtUtc { get; init; }
        public string UpdatedLabel => UpdatedAtUtc == default
            ? ""
            : "Шинэчлэгдсэн " + UpdatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd");
        public string Creator { get; }
        public string Company { get; }
        public string CompanyLabel => string.IsNullOrWhiteSpace(Company) ? "Байгууллага сонгогдоогүй" : Company;
        public string Connection { get; }
        public string Path { get; }
        public bool IsLegacy { get; }
        public string ServerProjectId { get; }
        public bool IsCloudOnly { get; }
        public bool CurrentUserIsCreator { get; }
        public IReadOnlyList<string> CurrentUserScopes { get; }
        public bool CanDelete =>
            CurrentUserIsCreator &&
            !string.IsNullOrWhiteSpace(ServerProjectId) &&
            CurrentUserScopes.Any(scope => scope.Equals("project.delete", StringComparison.OrdinalIgnoreCase));
        public bool CanLeave =>
            !CurrentUserIsCreator &&
            !string.IsNullOrWhiteSpace(ServerProjectId) &&
            CurrentUserScopes.Any(scope => scope.Equals("project.leave", StringComparison.OrdinalIgnoreCase));
        public string PreviewLabel => IsCloudOnly
            ? "CLOUD ERA"
            : Connection.StartsWith("Cloud", StringComparison.OrdinalIgnoreCase) ? "CLOUD MIRROR" : "LOCAL PROJECT";
        public ImageSource? ThumbnailSource => thumbnailSource;

        public event PropertyChangedEventHandler? PropertyChanged;

        public void SetThumbnail(ImageSource? source)
        {
            thumbnailSource = source;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ThumbnailSource)));
        }
    }

    private sealed record ClientTypeOption(string Label, string Value)
    {
        public override string ToString() => Label;
    }

    /// <summary>
    /// A person on the project team as the roster shows them.
    ///
    /// Status is the SENTENCE shown to a person; IsLeaving is the fact. They
    /// used to be one field: the sentence was built from a boolean and then
    /// another screen compared it back against the Mongolian literal
    /// "Идэвхтэй" to recover it. Rewording the label - or a stray
    /// look-alike letter - would have silently flipped that screen.
    /// </summary>
    private sealed record MemberRow(
        string Name,
        string Roles,
        string Email,
        string Identifier = "",
        string Status = "Идэвхтэй",
        bool IsInvitation = false,
        string[]? RoleCodes = null,
        bool IsLeaving = false);
    private sealed record ReportRow(string Type, string Title, string Status, int Version);
    private sealed record ArchiveRow(string Type, string Title, string Status, string ArchivedAt);
}
