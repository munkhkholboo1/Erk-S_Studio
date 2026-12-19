using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ErkS.Studio;

/// <summary>
/// The corner notice about an update (brand kit, updater/toast-studio-*): 380 wide, at the bottom right of
/// Studio's own window. A window of its own because the album page's PDF is a native child window that
/// covers anything WPF draws over it. Never takes the focus from the work.
/// </summary>
internal sealed class StudioUpdateToast : Window
{
    private readonly StackPanel words = new() { Margin = new Thickness(0, 0, 18, 0) };
    private readonly Grid layout = new();
    private readonly Window host;
    private readonly FrameworkElement area;
    private readonly Func<double> bottomOffset;
    private Rectangle? bar;
    private TextBlock? detail;

    /// <param name="area">The part of the host window whose corner it stands in.</param>
    /// <param name="bottomOffset">How far above the bottom edge (the chat button stands there in a project).</param>
    public StudioUpdateToast(Window host, FrameworkElement area, Func<double> bottomOffset)
    {
        this.host = host;
        this.area = area;
        this.bottomOffset = bottomOffset;
        StudioTheme.Apply(this);
        Title = "Erk-S Studio шинэчлэлт";
        Owner = host;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Width = 380;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;

        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
        layout.ColumnDefinitions.Add(new ColumnDefinition());
        layout.Children.Add(new Image
        {
            Source = SvgIconLoader.TryLoad(StudioWidgets.GetAssetPath("st-mark-dark.svg")),
            Width = 40,
            Height = 40,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        Grid.SetColumn(words, 1);
        words.VerticalAlignment = VerticalAlignment.Center;
        layout.Children.Add(words);
        Content = new Border
        {
            MinHeight = 104,
            Background = StudioTheme.PanelBrush,
            BorderBrush = StudioTheme.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(0, 14, 0, 14),
            Child = layout,
        };

        host.LocationChanged += Follow;
        host.SizeChanged += Follow;
        host.StateChanged += Follow;
        SizeChanged += (_, _) => MoveToCorner();
        Closed += (_, _) =>
        {
            host.LocationChanged -= Follow;
            host.SizeChanged -= Follow;
            host.StateChanged -= Follow;
        };
    }

    public void ShowDownloading(string version)
    {
        Begin($"Erk-S Studio {version} татаж байна", null);
        detail = Line("Эхэлж байна…", StudioTheme.MutedTextBrush);
        var track = new Grid { Height = 4, Margin = new Thickness(0, 10, 0, 10), HorizontalAlignment = HorizontalAlignment.Stretch };
        track.Children.Add(new Rectangle { RadiusX = 2, RadiusY = 2, Fill = StudioTheme.PanelRaisedBrush });
        bar = new Rectangle { RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(StudioTheme.BrandAccentColor), Width = 4, HorizontalAlignment = HorizontalAlignment.Left };
        track.Children.Add(bar);
        words.Children.Add(track);
        Line("Ажлаа үргэлжлүүлж болно.", StudioTheme.FaintTextBrush, 11);
        Present();
    }

    public void Progress(StudioUpdateProgress value)
    {
        if (bar is null || detail is null)
            return;
        string size = StudioUpdateWindow.SizeText(value);
        detail.Text = value.Percent is { } percent ? $"{percent}%" + (size.Length > 0 ? " · " + size : "") : size;
        bar.Width = Math.Max(4, (value.Percent ?? 0) / 100.0 * 288);
    }

    public void ShowReady(string version, Action restart, Action later)
    {
        Begin($"Erk-S Studio {version} бэлэн", null);
        Line("Дахин эхлүүлэхэд шинэ хувилбар нээгдэнэ.", StudioTheme.MutedTextBrush);
        Buttons(("Дахин эхлүүлэх", true, 150, restart), ("Дараа", false, 80, later));
        Present();
    }

    /// <summary>A release the changed files alone cannot bring: the window downloads the installer.</summary>
    public void ShowOffered(string version, Action open, Action later)
    {
        Begin($"Erk-S Studio {version} гарлаа", null);
        Line("Татаж суулгахад бэлэн.", StudioTheme.MutedTextBrush);
        Buttons(("Шинэчлэх", true, 150, open), ("Дараа", false, 80, later));
        Present();
    }

    public void ShowFailed(string current, bool offline, Action again)
    {
        Begin("Шинэчлэлт амжилтгүй", new SolidColorBrush(Color.FromRgb(0xF2, 0x6B, 0x6B)));
        Line((offline ? "Сүлжээ тасарсан. " : "Татаж дуусаагүй. ") + current + " хэвээр ажиллана.", StudioTheme.MutedTextBrush);
        Buttons(("Дахин оролдох", false, 140, again));
        Present();
    }

    private void Begin(string title, Brush? warning)
    {
        words.Children.Clear();
        bar = null;
        detail = null;
        var heading = new DockPanel();
        var close = new Button
        {
            Content = new StudioIcon(StudioIcons.Close, 12),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(4),
            MinHeight = 0,
            MinWidth = 0,
            ToolTip = "Хаах",
            Margin = new Thickness(6, -4, -8, 0),
        };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        heading.Children.Add(close);
        if (warning is not null)
        {
            var mark = new Grid { Width = 16, Height = 16, Margin = new Thickness(6, 0, 0, 0) };
            mark.Children.Add(new Ellipse { Fill = warning });
            mark.Children.Add(new TextBlock
            {
                Text = "!",
                FontSize = 11,
                FontWeight = FontWeights.ExtraBold,
                Foreground = StudioTheme.BrandBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
            DockPanel.SetDock(mark, Dock.Right);
            heading.Children.Add(mark);
        }
        heading.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13.5,
            FontWeight = FontWeights.Bold,
            Foreground = StudioTheme.TextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        });
        words.Children.Add(heading);
    }

    private TextBlock Line(string text, Brush brush, double size = 12)
    {
        var line = new TextBlock
        {
            Text = text,
            FontSize = size,
            Foreground = brush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, bar is null ? 4 : 0, 0, 0),
        };
        words.Children.Add(line);
        return line;
    }

    private void Buttons(params (string Text, bool Primary, double Width, Action Click)[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 9, 0, 0) };
        foreach ((string text, bool primary, double width, Action click) in items)
        {
            Button button = primary ? StudioWidgets.CreatePrimaryButton(text) : StudioWidgets.CreateButton(text);
            button.Width = width;
            button.MinHeight = 28;
            button.Height = 28;
            button.Padding = new Thickness(4, 0, 4, 0);
            button.FontSize = 12;
            button.Margin = new Thickness(0, 0, 8, 0);
            button.Click += (_, _) => click();
            row.Children.Add(button);
        }
        words.Children.Add(row);
    }

    private void Present()
    {
        if (!IsVisible)
            Show();
        MoveToCorner();
    }

    private void Follow(object? sender, EventArgs args)
    {
        // The host reports the change before its content is laid out at the new size.
        Dispatcher.BeginInvoke(new Action(MoveToCorner), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void MoveToCorner()
    {
        if (!IsVisible || host.WindowState == WindowState.Minimized || PresentationSource.FromVisual(area)?.CompositionTarget is not { } target)
            return;
        // From the area itself: a maximised window's own Left and Top are those it had before.
        Point corner = target.TransformFromDevice.Transform(area.PointToScreen(new Point(area.ActualWidth, area.ActualHeight)));
        Left = corner.X - ActualWidth - 20;
        Top = corner.Y - ActualHeight - bottomOffset();
    }
}
