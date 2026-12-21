using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ErkS.Studio.UpdateUi;
using ErkS.Sync.Core;

namespace ErkS.Studio.App.Tests;

/// <summary>The updater's window and the answer it keeps.</summary>
[Collection("windows")] // real WPF windows, each on its own thread: one at a time
public sealed class StudioUpdateWindowTests
{
    [Fact]
    public void SKIPPEDStaysSkippedAndTOMORROWEndsTomorrow()
    {
        var now = new DateTimeOffset(2026, 12, 19, 20, 0, 0, TimeSpan.FromHours(8));
        var choice = new UpdateChoice { SkippedVersion = "0.001.215", PostponedVersion = "0.001.216", PostponedUntilUtc = UpdateChoice.Tomorrow(now) };

        Assert.True(choice.Holds("v0.001.215", now.AddYears(1)));
        Assert.True(choice.Holds("0.001.216", now.AddHours(1)));
        Assert.False(choice.Holds("0.001.216", now.AddDays(2)));
        Assert.False(choice.Holds("0.001.217", now)); // a newer version is a new question
        Assert.False(choice.Holds("", now));
    }

    [Fact]
    public void ANAnswerIsReadBackAndABrokenFileIsNoAnswer()
    {
        string path = Path.Combine(Path.GetTempPath(), "erks-choice-" + Guid.NewGuid().ToString("N"), "update-choice.json");
        try
        {
            new UpdateChoice { SkippedVersion = "1.2" }.Save(path);
            Assert.Equal("1.2", UpdateChoice.Read(path).SkippedVersion);
            File.WriteAllText(path, "{ broken");
            Assert.False(UpdateChoice.Read(path).Holds("1.2", DateTimeOffset.UtcNow));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void NOTESAreTheItemsNotTheHeading()
    {
        Assert.Equal(["Нэг", "Хоёр"], UpdateScreen.NoteLines("Гарчиг\n- Нэг\n- Хоёр\n- Гурав", 2));
        Assert.Equal(["Зөвхөн мөр"], UpdateScreen.NoteLines("\n Зөвхөн мөр \n", 3));
        Assert.Empty(UpdateScreen.NoteLines(null, 3));
    }

    [Fact]
    public void THEDownloadSaysSizeSpeedAndTimeOnlyWhenKnown()
    {
        var value = new StudioUpdateProgress(48, "", 13_002_342, 27_053_261, 3_250_585);
        Assert.Equal("12.4 / 25.8 МБ", StudioUpdateWindow.SizeText(value));
        Assert.Equal(3.1.ToString("0.0", CultureInfo.CurrentCulture) + " МБ/с", StudioUpdateWindow.SpeedText(value));
        Assert.Equal("5 секунд орчим", StudioUpdateWindow.LeftText(value));
        Assert.Equal("", StudioUpdateWindow.LeftText(value with { BytesPerSecond = 0 }));
        Assert.Equal("", StudioUpdateWindow.SizeText(null));
    }

    [Fact]
    public async Task ASTOPPEDDownloadGoesOnFromWhereItStoppedAndIsStillVerified()
    {
        if (!StudioReleaseInfo.IsDevelopmentBuild)
        {
            // A released Studio never downloads over plain HTTP, and the local test server can only
            // speak HTTP: in a release build check that refusal instead of the resume.
            using var released = new StudioUpdateService();
            await Assert.ThrowsAsync<InvalidOperationException>(() => released.DownloadAsync(
                new StudioUpdateLatestResponse
                {
                    IsUpdateAvailable = true,
                    ProductCode = "ErkS.Studio",
                    Version = "0.0.0-test",
                    ServerUrl = "http://127.0.0.1:9",
                    DownloadUrl = "/updates/ErkS.Studio/ErkS_Studio_test.exe",
                    Sha256 = new string('0', 64),
                },
                new Immediate(_ => { }),
                CancellationToken.None));
            return;
        }

        byte[] release = new byte[3_000_000];
        new Random(7).NextBytes(release);
        string version = "0.0.0-test" + Guid.NewGuid().ToString("N")[..8];
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Erk-S Studio", "Updates", version);
        int port = FreePort();
        using var server = new System.Net.HttpListener();
        server.Prefixes.Add($"http://127.0.0.1:{port}/");
        server.Start();
        var ranges = new List<long>();
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                System.Net.HttpListenerContext context = await server.GetContextAsync();
                long from = context.Request.Headers["Range"] is { } range ? long.Parse(range["bytes=".Length..].TrimEnd('-'), CultureInfo.InvariantCulture) : 0;
                ranges.Add(from);
                context.Response.StatusCode = from > 0 ? 206 : 200;
                context.Response.ContentLength64 = release.Length - from;
                try
                {
                    for (long at = from; at < release.Length; at += 100_000)
                    {
                        await context.Response.OutputStream.WriteAsync(release.AsMemory((int)at, (int)Math.Min(100_000, release.Length - at)));
                        if (from == 0)
                            await Task.Delay(15);
                    }
                    context.Response.Close();
                }
                catch (System.Net.HttpListenerException)
                {
                    // the client stopped
                }
            }
        });
        try
        {
            var update = new StudioUpdateLatestResponse
            {
                IsUpdateAvailable = true,
                ProductCode = "ErkS.Studio",
                Version = version,
                ServerUrl = $"http://127.0.0.1:{port}",
                DownloadUrl = "/updates/ErkS.Studio/ErkS_Studio_test.exe",
                Sha256 = new string('0', 64), // not this file: what arrives must be refused at the end
            };
            using var service = new StudioUpdateService();
            using var stop = new CancellationTokenSource();
            var partWay = new Immediate(value =>
            {
                if (value.DoneBytes > 600_000)
                    stop.Cancel();
            });
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.DownloadAsync(update, partWay, stop.Token));
            string part = Path.Combine(folder, $"ErkS_Studio_{version}_Setup.exe.download");
            long kept = new FileInfo(part).Length;
            Assert.InRange(kept, 600_000, release.Length - 1);

            StudioUpdateProgress? first = null;
            StudioUpdateProgress? last = null;
            await Assert.ThrowsAnyAsync<Exception>(() => service.DownloadAsync(
                update,
                new Immediate(value =>
                {
                    if (value.DoneBytes == 0)
                        return;
                    first ??= value;
                    last = value;
                })));
            Assert.Equal([0, kept], ranges);
            Assert.True(first!.DoneBytes > kept);
            Assert.Equal(release.Length, last!.DoneBytes);
            Assert.False(File.Exists(part)); // refused, so not kept for the next time
            Assert.False(File.Exists(part[..^".download".Length]));
        }
        finally
        {
            server.Stop();
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class Immediate(Action<StudioUpdateProgress> report) : IProgress<StudioUpdateProgress>
    {
        public void Report(StudioUpdateProgress value) => report(value);
    }

    private static int FreePort()
    {
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        int port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    [Fact]
    public void EVERYStateIsDrawnAndAnswersAreRead() => OnStaThread(() =>
    {
        const string notes = "0.001.215\n- Шинэ лого, нээгдэх дэлгэц\n- Ажиллагаа хурдассан, алдааны засвар\n- Нүүр дэлгэц шинэчлэгдсэн";
        var screen = new UpdateScreen(StudioTheme.FontFamily);
        static void None()
        {
        }

        screen.ShowChecking("0.001.214", None);
        Save(screen, "1-checking");
        screen.ShowAvailable("0.001.214", "0.001.215", "25.8 МБ", notes, false, None);
        Save(screen, "2-available");
        Assert.Equal(UpdateAnswer.Now, screen.Answer);
        Assert.True(screen.CloseStudio);
        RadioButton[] answers = Descendants<RadioButton>(screen).ToArray();
        Assert.Equal(3, answers.Length);
        answers[2].IsChecked = true;
        Assert.Equal(UpdateAnswer.Skip, screen.Answer);
        answers[1].IsChecked = true;
        Assert.Equal(UpdateAnswer.Tomorrow, screen.Answer);
        screen.ShowAvailable("0.001.214", "0.001.215", "", notes, true, None);
        Assert.Equal(1, Descendants<RadioButton>(screen).Count(answer => answer.IsEnabled)); // a required one cannot be put off

        screen.ShowDownloading("0.001.215", None, None);
        screen.Progress(48, "12.4 / 25.8 МБ", "3.1 МБ/с", "5 секунд орчим");
        Save(screen, "3-downloading");
        screen.ShowPaused("0.001.215", 48, "12.4 / 25.8 МБ", None, None);
        Save(screen, "3-paused");
        screen.ShowInstalling("0.001.215", 2, 85);
        Save(screen, "4-installing");
        screen.ShowDone("0.001.215", notes, None, None);
        Save(screen, "5-done");
        screen.ShowLatest("0.001.215", None);
        Save(screen, "5-latest");
        bool again = false;
        screen.ShowFailed(UpdateStep.Download, "Татаж чадсангүй", "Сүлжээний холболт тасарсан (48%-д).", "0.001.214 хувилбар хэвээр ажиллана, ажил тань алдагдахгүй. Дахин оролдоход тасарсан газраасаа үргэлжилнэ.", None, "Дахин оролдох", () => again = true);
        Save(screen, "6-error");
        Descendants<Button>(screen).Last().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(again);
    });

    [Fact]
    public void THECornerNoticesArePictured() => OnStaThread(() =>
    {
        // Real windows, so only when a person asked for the pictures; the host stands off the screen.
        if (Environment.GetEnvironmentVariable("ERKS_STUDIO_RENDER_DIR") is not { Length: > 0 } folder)
            return;
        var area = new Grid();
        var host = new Window { Left = -9000, Top = -9000, Width = 900, Height = 600, ShowActivated = false, ShowInTaskbar = false, Content = area };
        host.Show();
        var toast = new StudioUpdateToast(host, area, () => 44);
        static void None()
        {
        }

        void Picture(string name)
        {
            toast.UpdateLayout();
            var content = (FrameworkElement)toast.Content;
            var picture = new RenderTargetBitmap((int)(content.ActualWidth * 2), (int)(content.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
            picture.Render(content);
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
            Directory.CreateDirectory(folder);
            using FileStream file = File.Create(Path.Combine(folder, "toast-" + name + ".png"));
            encoder.Save(file);
        }

        toast.ShowDownloading("0.001.215");
        toast.Progress(new StudioUpdateProgress(48, "", 13_002_342, 27_053_261, 3_250_585));
        Picture("1-downloading");
        toast.ShowReady("0.001.215", None, None);
        Picture("2-ready");
        toast.ShowOffered("0.001.215", None, None);
        Picture("3-offered");
        toast.ShowFailed("0.001.214", true, None);
        Picture("4-failed");
        toast.Close();
        host.Close();
    });

    /// <summary>Everything must fit the shape: nothing is laid out beyond the panel's text column except by the kit itself.</summary>
    private static void Save(UpdateScreen screen, string name)
    {
        screen.Measure(new Size(UpdateScreen.DesignWidth, UpdateScreen.DesignHeight));
        screen.Arrange(new Rect(0, 0, UpdateScreen.DesignWidth, UpdateScreen.DesignHeight));
        screen.UpdateLayout();
        foreach (TextBlock text in Descendants<TextBlock>(screen))
            Assert.True(text.TranslatePoint(new Point(text.ActualWidth, 0), screen).X <= 445, name + ": " + text.Text);
        // ERKS_STUDIO_RENDER_DIR: pictures for a person to compare with the kit's.
        if (Environment.GetEnvironmentVariable("ERKS_STUDIO_RENDER_DIR") is not { Length: > 0 } folder)
            return;
        var picture = new RenderTargetBitmap(1760, 1080, 192, 192, PixelFormats.Pbgra32);
        picture.Render(screen);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        Directory.CreateDirectory(folder);
        using FileStream file = File.Create(Path.Combine(folder, "update-" + name + ".png"));
        encoder.Save(file);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, index);
            if (child is T found)
                yield return found;
            foreach (T inner in Descendants<T>(child))
                yield return inner;
        }
    }

    private static void OnStaThread(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
