using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ErkS.Studio;

/// <summary>
/// The opening screen: the brand's shaped picture with the installed version and the real loading steps.
/// It runs on its own UI thread, so the bar keeps moving while the main window is being built
/// (same behaviour as Erk-S CAD's).
/// </summary>
internal static class StudioSplash
{
    /// <summary>A fast start must not make it flash: it stays at least this long.</summary>
    private const double MinimumSeconds = 1.2;

    private static double target = 0.08;
    private static volatile bool done;

    public static void Show()
    {
        if (StartedHidden())
            return;
        var thread = new Thread(Run) { IsBackground = true, Name = "splash" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>How far loading has really come (0..1); the bar eases up to it and never past it.</summary>
    public static void Report(double fraction) => Volatile.Write(ref target, Math.Clamp(fraction, 0, 1));

    /// <summary>The main window is on screen: fade away.</summary>
    public static void Close() => done = true;

    private static void Run()
    {
        try
        {
            var view = new StudioSplashView(InstalledVersion());
            var window = new Window
            {
                Title = "Erk-S Studio",
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                // On top without taking the focus: the main window activates itself.
                Topmost = true,
                ShowActivated = false,
                Width = StudioSplashView.DesignWidth,
                Height = StudioSplashView.DesignHeight,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = view,
            };
            var clock = Stopwatch.StartNew();
            double last = 0;
            double shown = double.NaN;
            window.ContentRendered += (_, _) => shown = clock.Elapsed.TotalSeconds;
            window.Closed += (_, _) => Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
            var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
            timer.Tick += (_, _) =>
            {
                double now = clock.Elapsed.TotalSeconds;
                double step = Math.Min(0.1, now - last);
                last = now;
                bool finished = done;
                double goal = finished ? 1 : Volatile.Read(ref target);
                view.Progress += (goal - view.Progress) * (1 - Math.Exp(-step * (finished ? 18 : 5)));
                if (finished && now - shown >= MinimumSeconds && (window.Opacity -= step * 5) <= 0)
                {
                    timer.Stop();
                    window.Close();
                }
            };
            window.Show();
            timer.Start();
            Dispatcher.Run();
        }
        catch (Exception exception)
        {
            // The opening screen never keeps Studio from opening.
            StudioExitLog.Write("splash: " + exception);
        }
    }

    /// <summary>The version the installer (or a live update) recorded; a development build says its own.</summary>
    private static string InstalledVersion()
    {
        string? installed = ErkS.Updates.InstallManifest.TryReadVersion(AppContext.BaseDirectory);
        string version = installed ?? FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).ProductVersion ?? "";
        return version.TrimStart('V', 'v').Split('+')[0];
    }

    /// <summary>Started minimised or hidden (an agent, a minimised shortcut): no opening screen.</summary>
    private static bool StartedHidden()
    {
        GetStartupInfo(out StartupInfo info);
        const int useShowWindow = 1;
        return (info.Flags & useShowWindow) != 0 && info.ShowWindow is 0 or 2 or 6 or 7 or 11;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public nint Reserved, Desktop, Title;
        public int X, Y, XSize, YSize, XChars, YChars, Fill, Flags;
        public short ShowWindow, Reserved2;
        public nint Reserved3, StdInput, StdOutput, StdError;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetStartupInfoW")]
    private static extern void GetStartupInfo(out StartupInfo info);
}

/// <summary>The brand's base picture plus version, «Ачаалж байна…» and the bar, at the kit's own coordinates (1x).</summary>
internal sealed class StudioSplashView(string version) : FrameworkElement
{
    public const double DesignWidth = 880;
    public const double DesignHeight = 540;

    private static readonly Brush Accent = Frozen(0xF0, 0x70, 0x30);
    private static readonly Brush Track = Frozen(0x22, 0x28, 0x34);
    private static readonly Brush Label = Frozen(0x84, 0x8C, 0x9C);
    private static readonly Brush Strong = Frozen(0xA8, 0xAF, 0xBC);
    private static readonly FontFamily Inter = LoadInter();

    private double progress;
    private BitmapImage? picture;

    public double Progress
    {
        get => progress;
        set
        {
            progress = value;
            InvalidateVisual();
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(DesignWidth, DesignHeight);

    protected override void OnRender(DrawingContext context)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        context.DrawImage(picture ??= LoadPicture(dpi > 1.01), new Rect(0, 0, DesignWidth, DesignHeight));
        double x = 70 + Write(context, "Хувилбар", FontWeights.SemiBold, 14, Label, 70, 334, dpi) + 5;
        Write(context, version, FontWeights.ExtraBold, 14, Strong, x, 334, dpi);
        Write(context, "Ачаалж байна…", FontWeights.SemiBold, 13, Label, 70, 410, dpi);
        context.DrawRoundedRectangle(Track, null, new Rect(70, 424, 300, 4), 2, 2);
        context.DrawRoundedRectangle(Accent, null, new Rect(70, 424, Math.Max(4, 300 * Math.Min(1, progress)), 4), 2, 2);
    }

    private static double Write(DrawingContext context, string text, FontWeight weight, double size, Brush brush, double x, double baseline, double dpi)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(Inter, FontStyles.Normal, weight, FontStretches.Normal),
            size,
            brush,
            dpi);
        context.DrawText(formatted, new Point(x, baseline - formatted.Baseline));
        return formatted.WidthIncludingTrailingWhitespace;
    }

    private static BitmapImage LoadPicture(bool dense)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri($"pack://application:,,,/ErkS.Studio;component/Assets/splash-studio-base{(dense ? "-2x" : "")}.png");
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static FontFamily LoadInter()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts");
        return Directory.Exists(folder)
            ? new FontFamily(new Uri(folder + Path.DirectorySeparatorChar), "./#Inter, Segoe UI")
            : new FontFamily("Segoe UI");
    }

    private static SolidColorBrush Frozen(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
