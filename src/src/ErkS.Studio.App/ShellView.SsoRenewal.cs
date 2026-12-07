using System.Windows.Threading;
using Microsoft.Win32;

namespace ErkS.Studio;

/// <summary>
/// Keeps the published handoff token renewed while Studio stays open.
/// </summary>
/// <remarks>
/// 🔴 EC, 2026-12-07: the token was asked for only at start and at sign-in, so a Studio left
/// open (or a token carried across restarts) ran out on the seventh day and every plugin and the
/// EC collaboration were refused. One scheduled check at the renewal point - not a poll - and one
/// more when the machine wakes, since a timer does not run while it sleeps.
/// </remarks>
internal sealed partial class ShellView
{
    private DispatcherTimer? ssoRenewalTimer;
    private bool ssoRenewalListensForResume;

    private void ScheduleSsoHandoffRenewal()
    {
        TimeSpan delay = account.SsoHandoffRenewalDelay();
        // DispatcherTimer takes at most int.MaxValue milliseconds (~24 days).
        if (delay > TimeSpan.FromDays(20))
            delay = TimeSpan.FromDays(20);

        if (ssoRenewalTimer is null)
        {
            ssoRenewalTimer = new DispatcherTimer();
            ssoRenewalTimer.Tick += async (_, _) =>
            {
                ssoRenewalTimer.Stop();
                await EnsureSsoHandoffTokenAsync();
            };
        }
        ssoRenewalTimer.Stop();
        ssoRenewalTimer.Interval = delay;
        ssoRenewalTimer.Start();

        if (!ssoRenewalListensForResume)
        {
            SystemEvents.PowerModeChanged += OnPowerModeChangedForSsoRenewal;
            ssoRenewalListensForResume = true;
        }
    }

    private void OnPowerModeChangedForSsoRenewal(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume)
            return;
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(async () => await EnsureSsoHandoffTokenAsync()));
    }

    private void StopSsoHandoffRenewal()
    {
        ssoRenewalTimer?.Stop();
        if (ssoRenewalListensForResume)
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChangedForSsoRenewal;
            ssoRenewalListensForResume = false;
        }
    }
}
