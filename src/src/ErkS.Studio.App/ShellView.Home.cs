using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using ErkS.Studio.UpdateUi;
using Path = System.IO.Path;

namespace ErkS.Studio;

/// <summary>
/// What Studio opens on (brand kit, home/home-studio): the three things a person comes to do, then their
/// projects in two SEPARATE parts - kept on this computer, and kept in the Erk-S cloud - so the two are never
/// taken for each other. At the side: what is new, an invitation waiting for an answer, the other programs.
/// </summary>
internal sealed partial class ShellView
{
    private const double HomeCardMinWidth = 232;
    private const double HomeSideWidth = 304;

    private static readonly Brush CloudBrush = CreateFrozen(Color.FromRgb(0x7C, 0xC4, 0xF0));
    private static readonly Brush CloudBorderBrush = CreateFrozen(Color.FromRgb(0x35, 0x55, 0x69));

    private readonly StudioProductCatalogService productCatalog = new();
    private readonly TextBlock homeGreeting = new()
    {
        FontSize = 24,
        FontWeight = FontWeights.Bold,
        Foreground = StudioTheme.TextBrush,
        TextWrapping = TextWrapping.Wrap,
    };
    private readonly TextBox homeSearchBox = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, MinHeight = 0, Padding = new Thickness(0) };
    private readonly UniformGrid homeLocalGrid = new() { Columns = 3 };
    private readonly UniformGrid homeCloudGrid = new() { Columns = 3 };
    private readonly TextBlock homeLocalEmpty = HomeHint();
    private readonly TextBlock homeCloudEmpty = HomeHint();
    private readonly TextBlock homeLocalCount = HomeCountText();
    private readonly TextBlock homeCloudCount = HomeCountText();
    private readonly TextBlock homeLocalAll = HomeLink("Бүгдийг харах");
    private readonly TextBlock homeCloudAll = HomeLink("Бүгдийг харах");
    private readonly StackPanel homeNewsLines = new();
    private readonly TextBlock homeNewsVersion = new() { FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = StudioTheme.MutedTextBrush };
    private readonly StackPanel homeInvitation = new();
    private readonly TextBlock homeInvitationCount = new() { FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Border homeInvitationBadge = new()
    {
        Background = StudioTheme.PrimaryBrush,
        CornerRadius = new CornerRadius(9),
        MinWidth = 18,
        Height = 18,
        Padding = new Thickness(5, 1, 5, 0),
        Margin = new Thickness(9, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Visibility = Visibility.Collapsed,
    };
    private readonly StackPanel homePlatformRows = new();
    private bool homeShowsAllLocal;
    private bool homeShowsAllCloud;
    private bool homeCatalogRequested;

    private UIElement BuildHomePage()
    {
        var main = new StackPanel();
        main.Children.Add(BuildHomeHeader());
        main.Children.Add(BuildHomeActions());
        main.Children.Add(BuildHomeProjectSection(
            StudioIcons.Computer,
            StudioTheme.TextBrush,
            "Энэ компьютер дээр",
            "Зөвхөн энд хадгалагдсан, бусад харахгүй",
            homeLocalCount,
            homeLocalAll,
            homeLocalGrid,
            homeLocalEmpty));
        main.Children.Add(BuildHomeProjectSection(
            StudioIcons.Cloud,
            CloudBrush,
            "Үүлэн ба хамтын ажил",
            "Erk-S үүлэнд, бусадтай хуваалцана",
            homeCloudCount,
            homeCloudAll,
            homeCloudGrid,
            homeCloudEmpty));
        homeLocalAll.MouseLeftButtonUp += (_, _) =>
        {
            homeShowsAllLocal = !homeShowsAllLocal;
            RefreshHomeRecentProjects();
        };
        homeCloudAll.MouseLeftButtonUp += (_, _) =>
        {
            homeShowsAllCloud = !homeShowsAllCloud;
            RefreshHomeRecentProjects();
        };

        var side = new StackPanel();
        side.Children.Add(homePosterCard);
        side.Children.Add(BuildHomeInvitationCard());
        side.Children.Add(BuildHomeNewsCard());
        side.Children.Add(BuildHomePlatformCard());

        var page = new Grid { Margin = new Thickness(40, 34, 40, 34) };
        page.ColumnDefinitions.Add(new ColumnDefinition());
        page.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(HomeSideWidth + 36) });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.Children.Add(main);
        page.Children.Add(side);
        page.SizeChanged += (_, args) =>
        {
            // A narrow window keeps the projects readable and puts the side cards under them.
            bool wide = args.NewSize.Width >= 2 * HomeCardMinWidth + HomeSideWidth + 60;
            page.ColumnDefinitions[1].Width = new GridLength(wide ? HomeSideWidth + 36 : 0);
            Grid.SetColumn(side, wide ? 1 : 0);
            Grid.SetRow(side, wide ? 0 : 1);
            side.Margin = wide ? new Thickness(36, 0, 0, 0) : new Thickness(0, 24, 0, 0);
            double width = wide ? args.NewSize.Width - HomeSideWidth - 36 : args.NewSize.Width;
            int columns = Math.Clamp((int)(width / HomeCardMinWidth), 1, 6);
            if (columns == homeLocalGrid.Columns)
                return;
            homeLocalGrid.Columns = homeCloudGrid.Columns = columns;
            RefreshHomeRecentProjects();
        };

        RefreshHomeGreeting();
        RefreshHomeRecentProjects();
        RefreshHomeNews();
        RefreshHomeInvitation();
        FillHomePlatformRows([]);
        return new ScrollViewer
        {
            Content = page,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
    }

    private UIElement BuildHomeHeader()
    {
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 26) };
        var search = new Border
        {
            Width = 240,
            Height = 38,
            Background = StudioTheme.InputBrush,
            BorderBrush = StudioTheme.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(20, 0, 0, 0),
        };
        var line = new DockPanel();
        var glass = new StudioIcon(StudioIcons.Search, 16) { Foreground = StudioTheme.MutedTextBrush, Margin = new Thickness(0, 0, 10, 0) };
        DockPanel.SetDock(glass, Dock.Left);
        line.Children.Add(glass);
        var hint = new TextBlock { Text = "Төсөл хайх", Foreground = StudioTheme.FaintTextBrush, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Margin = new Thickness(3, 0, 0, 0) };
        homeSearchBox.VerticalAlignment = VerticalAlignment.Center;
        homeSearchBox.VerticalContentAlignment = VerticalAlignment.Center;
        homeSearchBox.TextChanged += (_, _) =>
        {
            hint.Visibility = homeSearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            RefreshHomeRecentProjects();
        };
        var field = new Grid();
        field.Children.Add(homeSearchBox);
        field.Children.Add(hint);
        line.Children.Add(field);
        search.Child = line;
        DockPanel.SetDock(search, Dock.Right);
        header.Children.Add(search);

        var words = new StackPanel();
        words.Children.Add(homeGreeting);
        words.Children.Add(new TextBlock
        {
            Text = "Шинэ төсөл эхлэх, эсвэл өмнөхөө үргэлжлүүлэх",
            FontSize = 13,
            Foreground = StudioTheme.MutedTextBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
        });
        header.Children.Add(words);
        return header;
    }

    private UIElement BuildHomeActions()
    {
        var row = new UniformGrid { Rows = 1, Margin = new Thickness(-8, 0, -8, 28) };
        row.Children.Add(HomeAction(StudioIcons.Add, "Шинэ төсөл", "Нэр, хадгалах газар", true, async _ => await CreateProjectAsync()));
        row.Children.Add(HomeAction(StudioIcons.OpenFolder, "Төсөл нээх", "Хадгалсан файлаас", false, async _ => await OpenProjectFromFileAsync()));
        row.Children.Add(HomeAction(StudioIcons.Sources, "Эх үүсвэр авах", "EC, Revit, AutoCAD зураг", false, ShowSourceTargets));
        return row;
    }

    private static UIElement HomeAction(string icon, string title, string hint, bool primary, Action<FrameworkElement> click)
    {
        var tile = new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = new CornerRadius(7),
            Background = primary ? StudioTheme.PrimaryBrush : StudioTheme.PanelRaisedBrush,
            Margin = new Thickness(0, 0, 12, 0),
            Child = new StudioIcon(icon, 20) { Foreground = primary ? Brushes.White : StudioTheme.TextBrush },
        };
        StudioIcon.SetMonochrome(tile, primary);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = StudioTheme.TextBrush, TextTrimming = TextTrimming.CharacterEllipsis });
        words.Children.Add(new TextBlock { Text = hint, FontSize = 12, Foreground = StudioTheme.FaintTextBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        var layout = new DockPanel();
        DockPanel.SetDock(tile, Dock.Left);
        layout.Children.Add(tile);
        layout.Children.Add(words);
        Brush line = primary ? StudioTheme.MutedTextBrush : StudioTheme.BorderBrush;
        // A button, so the keyboard reaches it: these three are what the page is for.
        var button = new Button
        {
            Content = layout,
            Background = StudioTheme.PanelBrush,
            BorderBrush = line,
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(14, 19, 6, 19),
            Margin = new Thickness(8, 0, 8, 0),
            ToolTip = title,
        };
        button.Click += (_, _) => click(button);
        return button;
    }

    /// <summary>
    /// Sheets from the other programs arrive in a project's «Эх үүсвэр»: straight there when one is open,
    /// otherwise the person says which project they are for.
    /// </summary>
    private void ShowSourceTargets(FrameworkElement from)
    {
        if (projectWorkspaceOpen && state.HasOpenProject)
        {
            SelectPage(StudioPage.Sources);
            return;
        }
        var menu = new ContextMenu { PlacementTarget = from, Placement = PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = "Аль төсөлд авах вэ?", IsEnabled = false });
        foreach (ProjectRow row in projectRows.Where(row => !row.IsCloudOnly && row.MayEdit).OrderByDescending(row => row.UpdatedAtUtc).Take(8))
        {
            var item = new MenuItem { Header = new TextBlock { Text = $"{row.Name}  ·  {row.StorageState.StorageLabel}" } };
            item.Click += async (_, _) =>
            {
                await OpenProjectRowAsync(row);
                if (projectWorkspaceOpen && state.HasOpenProject)
                    SelectPage(StudioPage.Sources);
            };
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 1)
            menu.Items.Add(new MenuItem { Header = "Эхлээд төсөл үүсгэнэ үү", IsEnabled = false });
        menu.IsOpen = true;
    }

    private static UIElement BuildHomeProjectSection(
        string icon,
        Brush iconBrush,
        string title,
        string hint,
        TextBlock count,
        TextBlock all,
        UniformGrid grid,
        TextBlock empty)
    {
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        all.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(all, Dock.Right);
        heading.Children.Add(all);
        var glyph = new StudioIcon(icon, 20) { Foreground = iconBrush, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
        StudioIcon.SetMonochrome(glyph, true);
        DockPanel.SetDock(glyph, Dock.Left);
        heading.Children.Add(glyph);
        var name = new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.Bold, Foreground = StudioTheme.TextBrush, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(name, Dock.Left);
        heading.Children.Add(name);
        var badge = new Border
        {
            Background = StudioTheme.PanelRaisedBrush,
            CornerRadius = new CornerRadius(10),
            MinWidth = 21,
            Padding = new Thickness(6, 2, 6, 2),
            Margin = new Thickness(11, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = count,
        };
        DockPanel.SetDock(badge, Dock.Left);
        heading.Children.Add(badge);
        heading.Children.Add(new TextBlock
        {
            Text = hint,
            FontSize = 12.5,
            Foreground = StudioTheme.FaintTextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var section = new StackPanel { Margin = new Thickness(0, 0, 0, 22) };
        section.Children.Add(heading);
        section.Children.Add(empty);
        grid.Margin = new Thickness(-8, 0, -8, 0);
        section.Children.Add(grid);
        return section;
    }

    /// <summary>Both parts, rebuilt whenever the project list moves: the same rows the project page shows.</summary>
    private void RefreshHomeRecentProjects()
    {
        string query = homeSearchBox.Text.Trim();
        List<ProjectRow> rows = projectRows
            .Where(row => query.Length == 0 ||
                row.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                row.Code.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                row.Company.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .OrderByDescending(row => row.UpdatedAtUtc)
            .ThenBy(row => row.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();
        bool searching = query.Length > 0;
        FillHomeSection(
            rows.Where(row => row.StorageState.Storage == ProjectStorage.ThisComputer).ToList(),
            homeLocalGrid,
            homeLocalCount,
            homeLocalAll,
            homeLocalEmpty,
            homeShowsAllLocal || searching,
            searching ? "Хайлтад тохирох төсөл энд алга." : "Зөвхөн энэ компьютерт хадгалсан төсөл алга.");
        FillHomeSection(
            rows.Where(row => row.StorageState.Storage != ProjectStorage.ThisComputer).ToList(),
            homeCloudGrid,
            homeCloudCount,
            homeCloudAll,
            homeCloudEmpty,
            homeShowsAllCloud || searching,
            searching
                ? "Хайлтад тохирох төсөл энд алга."
                : account.IsSignedIn ? "Үүлэнд хадгалсан төсөл алга." : "Бүртгэлээрээ нэвтэрмэгц үүлэн төслүүд энд харагдана.");
        RefreshSharedWorkPage();
    }

    private void FillHomeSection(
        IReadOnlyList<ProjectRow> rows,
        UniformGrid grid,
        TextBlock count,
        TextBlock all,
        TextBlock empty,
        bool showAll,
        string emptyText)
    {
        count.Text = rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        empty.Text = emptyText;
        empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        all.Visibility = rows.Count > grid.Columns ? Visibility.Visible : Visibility.Collapsed;
        all.Text = showAll ? "Хураах" : "Бүгдийг харах";
        grid.Children.Clear();
        foreach (ProjectRow row in showAll ? rows : rows.Take(grid.Columns))
            grid.Children.Add(BuildHomeProjectCard(row));
    }

    /// <summary>
    /// One project. Its picture carries the two labels that tell where it lives and whether what is here is
    /// also there; a cloud project has the blue line around it, one kept on this computer a grey one.
    /// </summary>
    private UIElement BuildHomeProjectCard(ProjectRow row)
    {
        ProjectStorageState storage = row.StorageState;
        bool local = storage.Storage == ProjectStorage.ThisComputer;
        Brush line = local ? StudioTheme.BorderBrush : CloudBorderBrush;

        var picture = new Border { Height = 144, Background = StudioTheme.InputBrush, CornerRadius = new CornerRadius(9, 9, 0, 0), ClipToBounds = true };
        var layers = new Grid();
        var placeholder = new Image
        {
            Source = SvgIconLoader.TryLoad(StudioWidgets.GetAssetPath("st-mark-dark.svg")),
            Width = 40,
            Height = 40,
            Opacity = 0.16,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        layers.Children.Add(placeholder);
        layers.Children.Add(StorageBadge(storage));
        if (storage.SyncLabel.Length > 0)
            layers.Children.Add(SyncBadge(storage));
        picture.Child = layers;
        // Painted as the border's own background so the album's page follows the rounded corners. It arrives later.
        void Paint()
        {
            placeholder.Visibility = row.ThumbnailSource is null ? Visibility.Visible : Visibility.Collapsed;
            picture.Background = row.ThumbnailSource is null
                ? StudioTheme.InputBrush
                : new ImageBrush(row.ThumbnailSource) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
        }
        Paint();
        System.ComponentModel.PropertyChangedEventHandler changed = (_, args) =>
        {
            if (args.PropertyName == nameof(ProjectRow.ThumbnailSource))
                Paint();
        };
        picture.Loaded += (_, _) =>
        {
            row.PropertyChanged -= changed;
            row.PropertyChanged += changed;
            Paint();
        };
        picture.Unloaded += (_, _) => row.PropertyChanged -= changed;

        var words = new StackPanel { Margin = new Thickness(16, 12, 12, 14) };
        words.Children.Add(new TextBlock
        {
            Text = row.Name,
            FontSize = 13.5,
            FontWeight = FontWeights.Bold,
            Foreground = StudioTheme.TextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        words.Children.Add(new TextBlock
        {
            Text = local
                ? string.Join("  ·  ", new[] { HomeFolder(row.Path), Ago(row.UpdatedAtUtc, DateTimeOffset.Now) }.Where(part => part.Length > 0))
                : string.Join("  ·  ", new[] { Ago(row.UpdatedAtUtc, DateTimeOffset.Now), row.AccessLabel, row.Code }.Where(part => part.Length > 0)),
            FontSize = 12,
            Foreground = StudioTheme.FaintTextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 5, 0, 0),
        });

        var stack = new StackPanel();
        stack.Children.Add(picture);
        stack.Children.Add(words);
        var card = new Border
        {
            Background = StudioTheme.PanelBrush,
            BorderBrush = line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Margin = new Thickness(8, 0, 8, 14),
            VerticalAlignment = VerticalAlignment.Top,
            Cursor = System.Windows.Input.Cursors.Hand,
            Focusable = true,
            FocusVisualStyle = null,
            ToolTip = string.Join(Environment.NewLine, new[] { $"{row.Code} · {row.Name}", row.Stage, row.CompanyLabel, storage.StorageLabel, storage.SyncLabel, row.Path }.Where(part => part.Length > 0)),
            Child = stack,
        };
        System.Windows.Automation.AutomationProperties.SetName(card, $"{row.Name}, {storage.StorageLabel}, {storage.SyncLabel}");
        card.ContextMenu = BuildProjectCardMenu(row);
        card.MouseLeftButtonUp += async (_, _) => await OpenProjectRowAsync(row);
        card.KeyDown += async (_, args) =>
        {
            if (args.Key is not (System.Windows.Input.Key.Enter or System.Windows.Input.Key.Space))
                return;
            args.Handled = true;
            await OpenProjectRowAsync(row);
        };
        void Highlight() => card.BorderBrush = card.IsMouseOver || card.IsKeyboardFocused ? StudioTheme.MutedTextBrush : line;
        card.MouseEnter += (_, _) => Highlight();
        card.MouseLeave += (_, _) => Highlight();
        card.GotKeyboardFocus += (_, _) => Highlight();
        card.LostKeyboardFocus += (_, _) => Highlight();
        return card;
    }

    private static Border StorageBadge(ProjectStorageState storage)
    {
        bool local = storage.Storage == ProjectStorage.ThisComputer;
        Brush ink = local ? StudioTheme.TextBrush : StudioTheme.BrandBrush;
        var icon = new StudioIcon(local ? StudioIcons.Computer : StudioIcons.Cloud, 15) { Foreground = ink, Margin = new Thickness(0, 0, 5, 0) };
        StudioIcon.SetMonochrome(icon, true);
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(icon);
        line.Children.Add(new TextBlock { Text = storage.StorageLabel, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = ink, VerticalAlignment = VerticalAlignment.Center });
        return new Border
        {
            Background = local ? StudioTheme.BrandBrush : StudioTheme.TextBrush,
            BorderBrush = local ? StudioTheme.BorderHoverBrush : StudioTheme.TextBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(7, 2, 9, 2),
            Margin = new Thickness(10),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Child = line,
        };
    }

    private static Border SyncBadge(ProjectStorageState storage)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new Ellipse
        {
            Width = 8,
            Height = 8,
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Fill = storage.Sync switch
            {
                ProjectSyncState.UpToDate => StudioTheme.SuccessBrush,
                ProjectSyncState.ChangesToSend => StudioTheme.WarningBrush,
                ProjectSyncState.NewerInCloud => CloudBrush,
                ProjectSyncState.Failed => StudioTheme.DangerBrush,
                _ => StudioTheme.FaintTextBrush,
            },
        });
        line.Children.Add(new TextBlock { Text = storage.SyncLabel, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = StudioTheme.TextBrush, VerticalAlignment = VerticalAlignment.Center });
        return new Border
        {
            Background = CreateFrozen(Color.FromArgb(235, 0x0B, 0x12, 0x20)),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(9, 3, 9, 3),
            Margin = new Thickness(8),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = line,
        };
    }

    private Border BuildHomeInvitationCard()
    {
        homeInvitationBadge.Child = homeInvitationCount;
        return HomeSideCard("Урилга", homeInvitationBadge, homeInvitation);
    }

    /// <summary>The project invitation that has waited longest, answered here; the others and every other request are under «Мэдэгдэл».</summary>
    private void RefreshHomeInvitation()
    {
        List<StudioProjectMembershipInvitation> waiting = WaitingInvitations();
        homeInvitationCount.Text = waiting.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        homeInvitationBadge.Visibility = waiting.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        homeInvitation.Children.Clear();
        if (waiting.Count == 0)
        {
            homeInvitation.Children.Add(new TextBlock { Text = "Хариу хүлээж буй урилга алга.", FontSize = 12.5, Foreground = StudioTheme.FaintTextBrush });
        }
        else
        {
            homeInvitation.Children.Add(BuildInvitationRow(waiting[0]));
            if (waiting.Count > 1)
            {
                TextBlock others = HomeLink($"Бусад {waiting.Count - 1} урилга");
                others.Margin = new Thickness(0, 12, 0, 0);
                others.MouseLeftButtonUp += (_, _) => SelectPage(StudioPage.SharedWork);
                homeInvitation.Children.Add(others);
            }
        }
        RefreshSharedWorkPage();
    }

    private Border BuildHomeNewsCard()
    {
        var version = new Border
        {
            Background = StudioTheme.PanelRaisedBrush,
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(9, 2, 9, 2),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Child = homeNewsVersion,
        };
        return HomeSideCard("Шинэ зүйл", version, homeNewsLines);
    }

    private void RefreshHomeNews()
    {
        homeNewsLines.Children.Clear();
        homeNewsVersion.Text = newestRelease?.Version is { Length: > 0 } version ? version : StudioReleaseInfo.ShortVersion;
        List<string> lines = UpdateScreen.NoteLines(newestRelease?.DisplayNotes, 3);
        foreach (string text in lines)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
            var dot = new Ellipse { Width = 5.5, Height = 5.5, Fill = new SolidColorBrush(StudioTheme.BrandAccentColor), Margin = new Thickness(1, 6, 10, 0), VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(dot, Dock.Left);
            row.Children.Add(dot);
            row.Children.Add(new TextBlock
            {
                Text = text,
                ToolTip = text,
                FontSize = 12.5,
                Foreground = StudioTheme.MutedTextBrush,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                LineHeight = 17,
                MaxHeight = 34,
            });
            homeNewsLines.Children.Add(row);
        }
        if (lines.Count == 0)
            homeNewsLines.Children.Add(new TextBlock { Text = "Шинэчлэлийн тэмдэглэл уншигдаагүй байна.", FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = StudioTheme.FaintTextBrush, Margin = new Thickness(0, 0, 0, 9) });
        TextBlock read = HomeLink("Бүгдийг унших");
        read.Margin = new Thickness(0, 5, 0, 0);
        read.MouseLeftButtonUp += (_, _) => OpenExternal(productCatalog.SiteUrl + "/release-notes?product=" + StudioReleaseInfo.ProductCode);
        homeNewsLines.Children.Add(read);
    }

    private Border BuildHomePlatformCard() => HomeSideCard("Erk-S платформ", null, homePlatformRows);

    /// <summary>Reads the site's programs once per session, the first time the page is looked at.</summary>
    private async Task EnsureHomeCatalogAsync()
    {
        if (homeCatalogRequested)
            return;
        homeCatalogRequested = true;
        StudioCatalogSnapshot catalog = await productCatalog.ReadAsync();
        FillHomePlatformRows(catalog.Releases);
        // The owner's own list came with their rights and may already hold a newer one.
        if (!mayPublishPosters)
            ShowHomePosters(catalog.Posters);
    }

    private void FillHomePlatformRows(IReadOnlyList<StudioCatalogRelease> releases)
    {
        homePlatformRows.Children.Clear();
        homePlatformRows.Children.Add(PlatformRow("Erk-S CAD", "ec-mark-dark.svg", "", FindProgram("Erk-S CAD", "ErkS.CAD.UI.exe"), "/download/latest?product=ErkS.CAD"));
        homePlatformRows.Children.Add(PlatformRow("Erk-S Engine", "ee-mark-dark.svg", "", FindProgram("Erk-S Engine", "ErkSEngine.exe"), "/release-notes?product=ErkS.Engine"));
        foreach (StudioCatalogRelease release in releases)
        {
            string code = release.Product.ProductCode;
            if (release.Product.IsRoadmapOnly ||
                code.Equals(StudioReleaseInfo.ProductCode, StringComparison.OrdinalIgnoreCase) ||
                release.Product.Name is "Erk-S CAD" or "Erk-S Engine")
            {
                continue;
            }
            homePlatformRows.Children.Add(PlatformRow(release.Product.Name, null, release.Version, null, release.Product.ProductUrl));
        }
    }

    private UIElement PlatformRow(string name, string? mark, string version, string? exe, string page)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, mark is null ? 8 : 12) };
        string url = page.StartsWith('/') ? productCatalog.SiteUrl + page : page;
        if (mark is null)
        {
            // Add-ins for other programs: nothing to open here, only where they are fetched.
            TextBlock link = HomeLink("Үзэх");
            link.VerticalAlignment = VerticalAlignment.Center;
            link.MouseLeftButtonUp += (_, _) => OpenExternal(url);
            DockPanel.SetDock(link, Dock.Right);
            row.Children.Add(link);
        }
        else
        {
            bool downloads = page.StartsWith("/download/", StringComparison.Ordinal);
            Button open = StudioWidgets.CreateButton(exe is not null ? "Нээх" : downloads ? "Татах" : "Үзэх");
            open.Width = 74;
            open.Margin = new Thickness(0);
            open.ToolTip = exe is not null ? name + " нээх" : name + " энэ компьютерт суугаагүй байна." + (downloads ? " Сайтаас татна" : "");
            open.Click += (_, _) =>
            {
                if (exe is null)
                    OpenExternal(url);
                else
                    StartProgram(name, exe);
            };
            DockPanel.SetDock(open, Dock.Right);
            row.Children.Add(open);
            var picture = new Image { Source = SvgIconLoader.TryLoad(StudioWidgets.GetAssetPath(mark)), Width = 34, Height = 34, Margin = new Thickness(0, 0, 14, 0) };
            DockPanel.SetDock(picture, Dock.Left);
            row.Children.Add(picture);
        }
        var words = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = StudioTheme.TextBrush, FontSize = mark is null ? 12 : 13.5, Margin = new Thickness(0, 0, 8, 0), ToolTip = name };
        words.Inlines.Add(name);
        if (version.Length > 0)
            words.Inlines.Add(new Run("  " + version) { Foreground = StudioTheme.FaintTextBrush, FontSize = 11 });
        row.Children.Add(words);
        return row;
    }

    private static string? FindProgram(string folder, string exe)
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", folder, exe);
        return File.Exists(path) ? path : null;
    }

    private void StartProgram(string name, string exe)
    {
        try
        {
            using Process? started = Process.Start(new ProcessStartInfo { FileName = exe, WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = true });
            SetStatus(name + " нээгдэж байна…");
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            SetStatus($"{name} нээгдсэнгүй: {exception.Message}");
        }
    }

    private void RefreshHomeGreeting()
    {
        string name = account.Current is { } session ? AccountDisplayName(session) : "";
        homeGreeting.Text = name.Length == 0 ? "Сайн байна уу" : "Сайн байна уу, " + name;
    }

    private static Border HomeSideCard(string title, UIElement? beside, UIElement content)
    {
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var name = new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = StudioTheme.TextBrush, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(name, Dock.Left);
        heading.Children.Add(name);
        if (beside is not null)
        {
            if (beside is FrameworkElement { HorizontalAlignment: HorizontalAlignment.Stretch } next)
                next.HorizontalAlignment = HorizontalAlignment.Left;
            heading.Children.Add(beside);
        }
        var stack = new StackPanel();
        stack.Children.Add(heading);
        stack.Children.Add(content);
        return new Border
        {
            Background = StudioTheme.PanelBrush,
            BorderBrush = StudioTheme.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(19, 16, 19, 17),
            Margin = new Thickness(0, 0, 0, 16),
            Child = stack,
        };
    }

    private static TextBlock HomeHint() => new() { FontSize = 12.5, Foreground = StudioTheme.FaintTextBrush, Margin = new Thickness(0, 2, 0, 12), Visibility = Visibility.Collapsed };

    private static TextBlock HomeCountText() => new() { FontSize = 11, FontWeight = FontWeights.Bold, Foreground = StudioTheme.MutedTextBrush, HorizontalAlignment = HorizontalAlignment.Center };

    private static TextBlock HomeLink(string text)
    {
        var link = new TextBlock { Text = text, FontSize = 12.5, Foreground = StudioTheme.MutedTextBrush, Cursor = System.Windows.Input.Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left };
        link.MouseEnter += (_, _) => link.Foreground = StudioTheme.TextBrush;
        link.MouseLeave += (_, _) => link.Foreground = StudioTheme.MutedTextBrush;
        return link;
    }

    /// <summary>The folder the project's own folder stands in - where a person would look for it.</summary>
    private static string HomeFolder(string projectPath) =>
        Path.GetDirectoryName(Path.GetDirectoryName(projectPath) ?? "") ?? "";

    internal static string Ago(DateTimeOffset moment, DateTimeOffset now)
    {
        if (moment == default)
            return "";
        TimeSpan passed = now - moment;
        int days = (now.LocalDateTime.Date - moment.LocalDateTime.Date).Days;
        return passed.TotalMinutes < 1 ? "Дөнгөж сая"
            : passed.TotalHours < 1 ? $"{(int)passed.TotalMinutes} минутын өмнө"
            : days == 0 ? $"{(int)passed.TotalHours} цагийн өмнө"
            : days == 1 ? "Өчигдөр"
            : days < 8 ? $"{days} өдрийн өмнө"
            : moment.LocalDateTime.ToString("yyyy-MM-dd");
    }

    private void OpenExternal(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? target) || target.Scheme is not ("https" or "http"))
            return;
        try
        {
            using Process? browser = Process.Start(new ProcessStartInfo { FileName = target.ToString(), UseShellExecute = true });
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            SetStatus("Хөтөч нээгдсэнгүй: " + exception.Message);
        }
    }
}
