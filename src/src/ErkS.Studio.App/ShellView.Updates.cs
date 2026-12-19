using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ErkS.Sync.Core;

namespace ErkS.Studio;

/// <summary>
/// Studio's own update: the one check at start, the quiet download, the corner notice, the window, and the
/// rail's version line. The window is <see cref="StudioUpdateWindow"/>; every decision is kept here.
/// </summary>
internal sealed partial class ShellView : IStudioUpdateHost
{
    private StudioUpdateWindow? updateWindow;
    private StudioUpdateToast? updateToast;
    private CancellationTokenSource? backgroundDownload;
    private Task backgroundDownloadTask = Task.CompletedTask;
    private DispatcherTimer? updateReminder;

    /// <summary>The newest published release, installed or not: the home page's «Шинэ зүйл» reads it.</summary>
    private StudioUpdateLatestResponse? newestRelease;

    private static bool IsHeld(StudioUpdateLatestResponse update) =>
        !update.IsRequired && UpdateChoice.Read().Holds(update.Version, DateTimeOffset.UtcNow);

    private async Task CheckForProductUpdateAsync(bool interactive)
    {
        if (interactive && availableProductUpdate?.IsUpdateAvailable == true)
        {
            await ShowAvailableUpdateAsync(OpenUpdateWindow(), availableProductUpdate);
            return;
        }
        if (interactive)
            OpenUpdateWindow().ShowChecking();
        if (productUpdateCheckInProgress)
            return;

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
            newestRelease = result;
            RefreshHomeNews();
            availableProductUpdate = result.IsUpdateAvailable ? result : null;
            if (result.IsUpdateAvailable)
            {
                SetProductUpdateButtonLabel(string.IsNullOrWhiteSpace(result.Version) ? "Шинэ хувилбар" : result.Version);
                productUpdateButton.ToolTip = $"Erk-S Studio {result.Version} татаж суулгах";
                SetStatus($"Erk-S Studio {result.Version} шинэ хувилбар бэлэн байна.");
                if (updateWindow is { } asking)
                    await ShowAvailableUpdateAsync(asking, result);
                else if (IsHeld(result))
                    ScheduleUpdateReminder(result);
                else
                    PrepareProductUpdate(result);
                return;
            }

            SetProductUpdateButtonLabel("Шинэчлэлт");
            productUpdateButton.ToolTip = "Erk-S Studio шинэчлэлт шалгах";
            updateWindow?.ShowLatest();
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException or InvalidDataException or JsonException)
        {
            SetProductUpdateButtonLabel("Шинэчлэлт");
            productUpdateButton.ToolTip = "Шинэчлэлт шалгах үед алдаа гарлаа. Дахин оролдох";
            updateWindow?.ShowCheckFailed(
                exception is HttpRequestException or TaskCanceledException ? "erk-s.mn-тэй холбогдож чадсангүй." : exception.Message,
                () => _ = CheckForProductUpdateAsync(interactive: true));
        }
        finally
        {
            productUpdateCheckInProgress = false;
            productUpdateButton.IsEnabled = true;
            RefreshProductUpdateIndicator();
        }
    }

    private StudioUpdateWindow OpenUpdateWindow()
    {
        if (updateWindow is { } open)
        {
            open.Activate();
            return open;
        }
        CloseUpdateToast();
        var window = new StudioUpdateWindow(productUpdates, this) { Owner = StudioDialogFront.Owner(Window.GetWindow(Root)) };
        window.Closed += (_, _) => updateWindow = null;
        updateWindow = window;
        window.Show();
        return window;
    }

    private async Task ShowAvailableUpdateAsync(StudioUpdateWindow window, StudioUpdateLatestResponse update)
    {
        string size = preparedUpdateStaging is not null ? "татагдсан" : "";
        window.ShowAvailable(update, size);
        if (size.Length > 0)
            return;
        long bytes = await productUpdates.MeasureAsync(update);
        // Only while the choice is still what is on screen: the size never takes the person back a step.
        if (bytes > 0 && ReferenceEquals(updateWindow, window) && window.IsChoosing)
            window.ShowAvailable(update, $"{bytes / 1048576.0:0.0} МБ");
    }

    /// <summary>
    /// A new version is fetched in the background as soon as it is known (owner, 2026-10-26: files that are
    /// not loaded are replaced without closing; closing is asked only for loaded ones; Master, 2026-10-27:
    /// the laptop knew 127 and waited). Only changed files come: «live» ones go in now; the rest wait for
    /// Studio's own close - nothing is closed for the person, nothing is saved for them.
    /// </summary>
    private void PrepareProductUpdate(StudioUpdateLatestResponse update)
    {
        if (string.IsNullOrWhiteSpace(update.Version) || preparingUpdateVersion == update.Version)
            return;
        preparingUpdateVersion = update.Version;
        var cancellation = new CancellationTokenSource();
        backgroundDownload = cancellation;
        backgroundDownloadTask = PrepareProductUpdateAsync(update, cancellation.Token);
    }

    private async Task PrepareProductUpdateAsync(StudioUpdateLatestResponse update, CancellationToken cancellation)
    {
        try
        {
            StudioUpdateToast? toast = null;
            // Files already staged are read through in a moment: the notice comes only with a real download.
            var progress = new Progress<StudioUpdateProgress>(value =>
            {
                if (cancellation.IsCancellationRequested || value.Percent is null or >= 100 || value.BytesPerSecond <= 0)
                    return;
                if (toast is null && updateWindow is null)
                {
                    toast = OpenUpdateToast();
                    toast?.ShowDownloading(update.Version);
                }
                if (ReferenceEquals(toast, updateToast))
                    toast?.Progress(value);
            });
            StudioDeltaResult delta = await productUpdates.TryDeltaAsync(update, progress, cancellation);
            cancellation.ThrowIfCancellationRequested();
            switch (delta.Outcome)
            {
                case StudioDeltaOutcome.AppliedLive:
                    CloseUpdateToast();
                    AppliedLive(update);
                    break;
                case StudioDeltaOutcome.ReadyToRestart:
                    InstallOnClose(update, delta.Staging);
                    break;
                default:
                    OpenUpdateToast()?.ShowOffered(
                        update.Version,
                        () => _ = CheckForProductUpdateAsync(interactive: true),
                        CloseUpdateToast);
                    break;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            preparingUpdateVersion = "";
            CloseUpdateToast();
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or InvalidOperationException or TaskCanceledException or UnauthorizedAccessException)
        {
            preparingUpdateVersion = ""; // the next notice tries again; the button still offers it
            OpenUpdateToast()?.ShowFailed(
                StudioDeltaUpdate.InstalledVersion ?? StudioReleaseInfo.ShortVersion,
                exception is HttpRequestException { StatusCode: null } or TaskCanceledException,
                () => PrepareProductUpdate(update));
        }
    }

    async Task<StudioDeltaResult> IStudioUpdateHost.StageAsync(
        StudioUpdateLatestResponse update,
        IProgress<StudioUpdateProgress> progress,
        CancellationToken cancellation)
    {
        // One download at a time: both write the same «.part» files.
        backgroundDownload?.Cancel();
        await backgroundDownloadTask;
        return await productUpdates.TryDeltaAsync(update, progress, cancellation);
    }

    public void InstallOnClose(StudioUpdateLatestResponse update, string staging)
    {
        preparedUpdateStaging = staging;
        preparedUpdate = update;
        productUpdateButton.ToolTip = $"Erk-S Studio {update.Version} татагдсан — Studio-г хаахад сууна (одоо суулгах бол дарна уу)";
        SetStatus($"Erk-S Studio {update.Version} татагдлаа — Studio-г хаахад сууна.");
        OpenUpdateToast()?.ShowReady(
            update.Version,
            () =>
            {
                CloseUpdateToast();
                _ = OpenUpdateWindow().InstallNowAsync(update);
            },
            CloseUpdateToast);
    }

    void IStudioUpdateHost.Held(StudioUpdateLatestResponse update)
    {
        backgroundDownload?.Cancel();
        ScheduleUpdateReminder(update);
        RefreshProductUpdateIndicator();
        SetStatus(UpdateChoice.Read().SkippedVersion == update.Version
            ? $"Erk-S Studio {update.Version} хувилбарыг алгаслаа. Дараагийн хувилбар гарахад мэдэгдэнэ."
            : $"Erk-S Studio {update.Version} шинэчлэлтийг маргааш сануулна.");
    }

    public void AppliedLive(StudioUpdateLatestResponse update)
    {
        availableProductUpdate = null;
        SetProductUpdateButtonLabel("Шинэчлэлт");
        productUpdateButton.ToolTip = "Erk-S Studio шинэчлэлт шалгах";
        SetStatus($"Erk-S Studio {update.Version} шинэчлэлт Studio-г хаалгүйгээр орлоо.");
        RefreshProductUpdateIndicator();
    }

    /// <summary>One wake-up at the hour the person was promised, for a Studio left open overnight.</summary>
    private void ScheduleUpdateReminder(StudioUpdateLatestResponse update)
    {
        updateReminder?.Stop();
        updateReminder = null;
        UpdateChoice choice = UpdateChoice.Read();
        TimeSpan wait = choice.PostponedUntilUtc - DateTimeOffset.UtcNow;
        if (choice.SkippedVersion == update.Version || choice.PostponedVersion != update.Version || wait <= TimeSpan.Zero || wait > TimeSpan.FromDays(2))
            return;
        updateReminder = new DispatcherTimer { Interval = wait + TimeSpan.FromSeconds(1) };
        updateReminder.Tick += (_, _) =>
        {
            updateReminder?.Stop();
            updateReminder = null;
            RefreshProductUpdateIndicator();
            if (preparedUpdateStaging is { } staging)
                InstallOnClose(update, staging);
            else
                PrepareProductUpdate(update);
        };
        updateReminder.Start();
    }

    /// <summary>Studio closes by the person's own hand: a fetched update goes in behind it, Studio is not started again.</summary>
    private void ApplyPreparedUpdateOnClose()
    {
        updateReminder?.Stop();
        backgroundDownload?.Cancel();
        if (preparedUpdateStaging is not { } staging || StudioDeltaUpdate.ApplierLaunched || (preparedUpdate is { } held && IsHeld(held)))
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

    private StudioUpdateToast? OpenUpdateToast()
    {
        if (updateToast is { } open)
            return open;
        if (Window.GetWindow(Root) is not { IsVisible: true } host || Root is not FrameworkElement area)
            return null;
        var toast = new StudioUpdateToast(host, area, () => projectWorkspaceOpen ? 92 : 44);
        toast.Closed += (_, _) =>
        {
            if (ReferenceEquals(updateToast, toast))
                updateToast = null;
        };
        updateToast = toast;
        return toast;
    }

    private void CloseUpdateToast() => updateToast?.Close();

    /// <summary>
    /// The rail's version line: which version this is and whether it is the newest, and unmistakable once a
    /// newer one waits, so nobody has to walk to the project list to find out.
    /// </summary>
    private UIElement BuildRailUpdateRow()
    {
        railUpdateRow.Padding = new Thickness(10, 5, 10, 5);
        railUpdateRow.CornerRadius = new CornerRadius(6);
        railUpdateRow.Cursor = System.Windows.Input.Cursors.Hand;
        railUpdateRow.MouseLeftButtonUp += async (_, _) =>
            await CheckForProductUpdateAsync(interactive: true);

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        railUpdateDot.VerticalAlignment = VerticalAlignment.Center;
        railUpdateDot.Margin = new Thickness(4, 0, 9, 0);
        row.Children.Add(railUpdateDot);
        railUpdateText.FontSize = 11.5;
        railUpdateText.VerticalAlignment = VerticalAlignment.Center;
        railUpdateText.TextTrimming = TextTrimming.CharacterEllipsis;
        railUpdateText.MaxWidth = 190;
        row.Children.Add(railUpdateText);
        railUpdateRow.Child = row;

        RefreshProductUpdateIndicator();
        return railUpdateRow;
    }

    /// <summary>Puts the update state on the rail, from one description of that state.</summary>
    private void RefreshProductUpdateIndicator()
    {
        string current = StudioDeltaUpdate.InstalledVersion ?? StudioReleaseInfo.ShortVersion;
        bool waiting = availableProductUpdate?.IsUpdateAvailable == true;
        bool loud = waiting && !IsHeld(availableProductUpdate!);
        railUpdateRow.Background = loud ? StudioTheme.PrimaryBrush : Brushes.Transparent;
        railUpdateText.Foreground = loud ? Brushes.White : StudioTheme.MutedTextBrush;
        railUpdateText.FontWeight = loud ? FontWeights.SemiBold : FontWeights.Normal;
        railUpdateDot.Fill = productUpdateCheckInProgress || (!waiting && newestRelease is null)
            ? StudioTheme.FaintTextBrush
            : loud ? Brushes.White : waiting ? StudioTheme.WarningBrush : StudioTheme.SuccessBrush;
        railUpdateText.Text = productUpdateCheckInProgress
            ? "Шалгаж байна…"
            : waiting
                ? "Шинэ хувилбар " + (availableProductUpdate!.Version ?? "").Trim()
                : newestRelease is null ? "Хувилбар " + current : current + " · сүүлийнх";
        railUpdateRow.ToolTip = waiting
            ? $"Одоогийн хувилбар {current}. Дарж шинэчилнэ үү"
            : "Erk-S Studio шинэчлэлт шалгах";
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
}
