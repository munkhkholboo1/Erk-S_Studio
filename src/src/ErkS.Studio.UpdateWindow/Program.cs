using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace ErkS.Studio.UpdateUi;

/// <summary>
/// <c>ErkS.Studio.UpdateWindow --install DIR --staging DIR --version V --studio PID</c>, then on standard input:
/// the applier's process id, its exe, its arguments (a line each) and the release notes to the end.
/// Studio starts it just before closing; it shows the applier's real work and, when that ends, the result.
/// It replaces nothing itself, and closing it never stops the update.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string install = Option(args, "--install");
        string staging = Option(args, "--staging");
        if (install.Length == 0 || staging.Length == 0)
            return 2;
        int.TryParse(Option(args, "--studio"), out int studio);
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        return app.Run(new InstallWindow(install, staging, Option(args, "--version"), studio));
    }

    private static string Option(string[] args, string name)
    {
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : "";
    }
}

internal sealed class InstallWindow : Window
{
    private readonly UpdateScreen screen = new(new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#Inter"));
    private readonly string install;
    private readonly string staging;
    private readonly string version;
    private readonly int studio;
    private readonly FileSystemWatcher? watcher;
    private string applier = "";
    private string applierArguments = "";
    private string notes = "";
    private int total;
    private int replaced;
    private int phase = 1;

    public InstallWindow(string install, string staging, string version, int studio)
    {
        this.install = install;
        this.staging = staging;
        this.version = version;
        this.studio = studio;
        UpdateScreen.Dress(this, screen);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        screen.ShowInstalling(version, phase, null);
        try
        {
            // The applier writes each file as «name.erks-new» and renames it into place: one rename, one file done.
            total = Directory.GetFiles(Path.Combine(staging, "files")).Length;
            watcher = new FileSystemWatcher(install) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName, InternalBufferSize = 64 * 1024 };
            watcher.Renamed += (_, change) =>
            {
                if (change.OldFullPath.EndsWith(".erks-new", StringComparison.OrdinalIgnoreCase))
                    Dispatcher.BeginInvoke(new Action(FileReplaced));
            };
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException)
        {
            total = 0; // the bar then only says that work is going on
        }
        Closed += (_, _) => watcher?.Dispose();
        Loaded += async (_, _) => await RunAsync();
    }

    private void FileReplaced()
    {
        replaced++;
        if (phase <= 2)
            Show(2);
    }

    private void Show(int now)
    {
        phase = now;
        screen.ShowInstalling(version, now, total > 0 && replaced > 0 ? Math.Min(99, replaced * 100.0 / total) : null);
    }

    private async Task RunAsync()
    {
        int id = await Task.Run(ReadOrders);
        if (id == 0)
        {
            Close(); // Studio could not start the applier: it says so itself
            return;
        }
        await WatchAsync(Find(id));
    }

    private int ReadOrders()
    {
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        int.TryParse(input.ReadLine(), out int id);
        applier = input.ReadLine() ?? "";
        applierArguments = input.ReadLine() ?? "";
        notes = input.ReadToEnd();
        return id;
    }

    private async Task WatchAsync(Process? process)
    {
        if (studio > 0 && Find(studio) is { } open)
            await Task.Run(open.WaitForExit);
        if (phase < 2)
            Show(2);
        if (process is not null)
            await Task.Run(process.WaitForExit);
        // The applier writes one of the two, whatever happened; neither means it did not get that far.
        string failed = TakeFailed();
        if (failed.Length == 0 && File.Exists(Path.Combine(staging, "applied.txt")))
        {
            phase = 3;
            screen.ShowDone(version, notes, Close, OpenStudio);
            Activate();
            return;
        }
        phase = 3;
        screen.ShowFailed(
            UpdateStep.Install,
            "Суулгаж чадсангүй",
            failed.Length > 0 ? failed : "Файлуудыг сольж дуусгасангүй.",
            "Хуучин хувилбар хэвээр ажиллана, ажил тань алдагдахгүй.",
            Close,
            "Дахин оролдох",
            async () => await RetryAsync());
        Activate();
    }

    private async Task RetryAsync()
    {
        replaced = 0;
        Show(2);
        try
        {
            await WatchAsync(Process.Start(new ProcessStartInfo(applier, applierArguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(applier) ?? "",
            }));
        }
        catch (Exception exception) when (exception is InvalidOperationException || exception is System.ComponentModel.Win32Exception || exception is FileNotFoundException)
        {
            await WatchAsync(null);
        }
    }

    /// <summary>The applier's sentence, taken here so Studio does not say the same again at its next start.</summary>
    private string TakeFailed()
    {
        try
        {
            string path = Path.Combine(staging, "failed.txt");
            if (!File.Exists(path))
                return "";
            string text = File.ReadAllText(path).Trim();
            File.Delete(path);
            return text;
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            return "";
        }
    }

    private void OpenStudio()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(install, "ErkS.Studio.exe")) { UseShellExecute = true, WorkingDirectory = install });
        }
        catch (Exception exception) when (exception is InvalidOperationException || exception is System.ComponentModel.Win32Exception || exception is FileNotFoundException)
        {
            MessageBox.Show(this, "Erk-S Studio нээгдсэнгүй: " + exception.Message, Title);
        }
        Close();
    }

    private static Process? Find(int id)
    {
        try
        {
            return Process.GetProcessById(id);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
