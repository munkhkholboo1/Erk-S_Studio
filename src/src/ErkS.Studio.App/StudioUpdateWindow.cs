using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using ErkS.Studio.UpdateUi;
using ErkS.Sync.Core;

namespace ErkS.Studio;

/// <summary>What the update window asks of the shell that opened it.</summary>
internal interface IStudioUpdateHost
{
    /// <summary>Fetches the changed files, taking over from the quiet background download when one is running.</summary>
    Task<StudioDeltaResult> StageAsync(StudioUpdateLatestResponse update, IProgress<StudioUpdateProgress> progress, CancellationToken cancellation);

    /// <summary>The files are here and the person closes Studio themselves: they go in then.</summary>
    void InstallOnClose(StudioUpdateLatestResponse update, string staging);

    /// <summary>The person said «маргааш» or «алгасах».</summary>
    void Held(StudioUpdateLatestResponse update);

    void AppliedLive(StudioUpdateLatestResponse update);
}

/// <summary>
/// The updater's own window, beside Studio's: checking, the choice, the download. From «суулгах» on Studio is
/// closed and the same window is drawn by ErkS.Studio.UpdateWindow.exe.
/// </summary>
internal sealed class StudioUpdateWindow : Window
{
    private readonly UpdateScreen screen = new(StudioTheme.FontFamily);
    private readonly StudioUpdateService service;
    private readonly IStudioUpdateHost host;
    private StudioUpdateLatestResponse? update;
    private CancellationTokenSource? download;
    private StudioUpdateProgress? last;
    private bool pausing;
    private bool closeStudio = true;
    private bool closed;

    public StudioUpdateWindow(StudioUpdateService service, IStudioUpdateHost host)
    {
        this.service = service;
        this.host = host;
        UpdateScreen.Dress(this, screen);
        Icon = SvgIconLoader.TryLoad(StudioWidgets.GetAssetPath("st-mark-dark.svg"));
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = true;
        Closed += (_, _) =>
        {
            closed = true;
            download?.Cancel(); // what has come stays on the disk; the next time goes on from there
        };
        ShowChecking();
    }

    public bool IsChoosing { get; private set; }

    private static string Current => StudioDeltaUpdate.InstalledVersion ?? StudioReleaseInfo.ShortVersion;

    public void ShowChecking() => screen.ShowChecking(Current, Close);

    public void ShowLatest() => screen.ShowLatest(Current, Close);

    public void ShowCheckFailed(string reason, Action again) => screen.ShowFailed(
        UpdateStep.Check,
        "Шалгаж чадсангүй",
        reason,
        $"{Current} хувилбар хэвээр ажиллана. Интернэт холболтоо шалгаад дахин оролдоно уу.",
        Close,
        "Дахин оролдох",
        again);

    public void ShowAvailable(StudioUpdateLatestResponse available, string size)
    {
        update = available;
        IsChoosing = true;
        screen.ShowAvailable(Current, available.Version, size, available.DisplayNotes, available.IsRequired, Continue);
    }

    /// <summary>«Дахин эхлүүлэх» on the corner notice: the choice is already made.</summary>
    public Task InstallNowAsync(StudioUpdateLatestResponse available)
    {
        update = available;
        closeStudio = true;
        return DownloadAsync();
    }

    private void Continue()
    {
        StudioUpdateLatestResponse asked = update!;
        IsChoosing = false;
        if (screen.Answer != UpdateAnswer.Now)
        {
            try
            {
                UpdateChoice choice = UpdateChoice.Read();
                if (screen.Answer == UpdateAnswer.Skip)
                {
                    choice.SkippedVersion = asked.Version;
                }
                else
                {
                    choice.PostponedVersion = asked.Version;
                    choice.PostponedUntilUtc = UpdateChoice.Tomorrow(DateTimeOffset.Now);
                }
                choice.Save();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Still held for this run; asked again at the next start.
            }
            host.Held(asked);
            Close();
            return;
        }
        closeStudio = screen.CloseStudio;
        _ = DownloadAsync();
    }

    private async Task DownloadAsync()
    {
        StudioUpdateLatestResponse asked = update!;
        pausing = false;
        var cancellation = new CancellationTokenSource();
        download = cancellation;
        screen.ShowDownloading(asked.Version, Close, Pause);
        Report(last);
        var progress = new Progress<StudioUpdateProgress>(value =>
        {
            if (ReferenceEquals(download, cancellation) && !cancellation.IsCancellationRequested)
                Report(value);
        });
        try
        {
            StudioDeltaResult delta = await host.StageAsync(asked, progress, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            switch (delta.Outcome)
            {
                case StudioDeltaOutcome.AppliedLive:
                    host.AppliedLive(asked); // contract 5a: nothing to close, nothing to ask
                    screen.ShowDone(asked.Version, asked.DisplayNotes, Close, open: null);
                    return;
                case StudioDeltaOutcome.ReadyToRestart when !closeStudio:
                    host.InstallOnClose(asked, delta.Staging);
                    Close();
                    return;
                case StudioDeltaOutcome.ReadyToRestart:
                    screen.ShowInstalling(asked.Version, 1, null);
                    StudioDeltaUpdate.LaunchApplier(delta.Staging, relaunchStudio: true, asked);
                    ExitStudioForUpdate();
                    return;
            }

            string installer = await service.DownloadAsync(asked, progress, cancellation.Token);
            screen.ShowInstalling(asked.Version, 1, null);
            await service.VerifyAndLaunchInstallerAsync(installer, asked, cancellation.Token);
            ExitStudioForUpdate();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (pausing && !closed)
                screen.ShowPaused(asked.Version, last?.Percent, SizeText(last), Close, () => _ = DownloadAsync());
        }
        catch (Exception exception) when (
            exception is HttpRequestException or IOException or InvalidDataException or Win32Exception or InvalidOperationException or
                UnauthorizedAccessException or TaskCanceledException)
        {
            if (closed)
                return;
            bool network = exception is HttpRequestException or TaskCanceledException or IOException { InnerException: System.Net.Sockets.SocketException };
            string at = last?.Percent is > 0 and < 100 ? $" ({last.Percent}%-д)" : "";
            screen.ShowFailed(
                UpdateStep.Download,
                "Татаж чадсангүй",
                network ? $"Сүлжээний холболт тасарсан{at}." : exception.Message,
                $"{Current} хувилбар хэвээр ажиллана, ажил тань алдагдахгүй." +
                    (network ? " Дахин оролдоход тасарсан газраасаа үргэлжилнэ." : ""),
                Close,
                "Дахин оролдох",
                () => _ = DownloadAsync());
        }
        finally
        {
            if (ReferenceEquals(download, cancellation))
                download = null;
            cancellation.Dispose();
        }
    }

    private void Pause()
    {
        pausing = true;
        download?.Cancel();
    }

    private void Report(StudioUpdateProgress? value)
    {
        if (value is null)
            return;
        last = value;
        screen.Progress(value.Percent, SizeText(value), SpeedText(value), LeftText(value));
    }

    internal static string SizeText(StudioUpdateProgress? value) => value is not { DoneBytes: > 0 }
        ? ""
        : value.TotalBytes > 0
            ? $"{Megabytes(value.DoneBytes)} / {Megabytes(value.TotalBytes)} МБ"
            : $"{Megabytes(value.DoneBytes)} МБ";

    internal static string SpeedText(StudioUpdateProgress value) =>
        value.BytesPerSecond > 0 ? $"{value.BytesPerSecond / 1048576:0.0} МБ/с" : "";

    internal static string LeftText(StudioUpdateProgress value)
    {
        if (value.BytesPerSecond <= 0 || value.TotalBytes <= 0 || value.DoneBytes >= value.TotalBytes)
            return "";
        double seconds = (value.TotalBytes - value.DoneBytes) / value.BytesPerSecond;
        return seconds < 60 ? $"{Math.Max(1, Math.Ceiling(seconds)):0} секунд орчим" : $"{Math.Ceiling(seconds / 60):0} минут орчим";
    }

    private static string Megabytes(long bytes) => (bytes / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    private static void ExitStudioForUpdate()
    {
        AppDomain.CurrentDomain.SetData("ErkS.Studio.ExitReason", "update window: closing for the update");
        var failSafeExit = new Thread(() =>
        {
            Thread.Sleep(TimeSpan.FromSeconds(3));
            Environment.Exit(0);
        })
        {
            IsBackground = false,
            Name = "Erk-S Studio update handoff",
        };
        failSafeExit.Start();
        Application.Current.Shutdown();
    }
}
