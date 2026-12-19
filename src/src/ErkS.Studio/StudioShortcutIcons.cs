using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;

namespace ErkS.Studio;

/// <summary>
/// After an update the shortcuts (desktop, Start, taskbar pin) that open THIS exe show the new icon.
/// Windows keeps serving an exe's old icon from its cache when only the exe changed; a shortcut pointed
/// at the .ico beside it is read anew. Nothing else about a shortcut, and no other product's, is touched.
/// Same as Erk-S CAD's.
/// </summary>
internal static class StudioShortcutIcons
{
    private static string MarkerPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Erk-S Studio",
        "shortcut-icon.txt");

    /// <summary>Once per icon and install folder, in the background.</summary>
    public static void RefreshInBackground()
    {
        string? exe = Environment.ProcessPath;
        string icon = Path.Combine(AppContext.BaseDirectory, "Assets", "st.ico");
        if (exe is null || !File.Exists(icon))
            return;
        var thread = new Thread(() =>
        {
            try
            {
                string stamp = exe + "|" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(icon)));
                string[] known = File.Exists(MarkerPath) ? File.ReadAllLines(MarkerPath) : [];
                if (known.Contains(stamp))
                    return;
                Refresh(Folders(), exe, icon);
                const int associationsChanged = 0x08000000;
                SHChangeNotify(associationsChanged, 0, 0, 0);
                Directory.CreateDirectory(Path.GetDirectoryName(MarkerPath)!);
                File.WriteAllLines(
                    MarkerPath,
                    known.Where(line => !line.StartsWith(exe + "|", StringComparison.OrdinalIgnoreCase)).Append(stamp));
            }
            catch (Exception exception)
            {
                StudioExitLog.Write("shortcut icons: " + exception.Message);
            }
        })
        {
            IsBackground = true,
            Name = "shortcut-icons",
            Priority = ThreadPriority.BelowNormal,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private static IEnumerable<string> Folders()
    {
        foreach (Environment.SpecialFolder folder in new[]
        {
            Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.CommonDesktopDirectory,
            Environment.SpecialFolder.Programs,
            Environment.SpecialFolder.CommonPrograms,
        })
        {
            yield return Environment.GetFolderPath(folder);
        }
        yield return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch");
    }

    /// <summary>Points the shortcuts to <paramref name="exe"/> at <paramref name="icon"/>; how many changed.</summary>
    internal static int Refresh(IEnumerable<string> folders, string exe, string icon)
    {
        int changed = 0;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (string folder in folders.Where(f => f.Length > 0 && Directory.Exists(f)).Distinct(StringComparer.OrdinalIgnoreCase))
            foreach (string path in Directory.EnumerateFiles(folder, "*.lnk", options))
            {
                object link = new ShellLink();
                try
                {
                    var file = (IPersistFile)link;
                    file.Load(path, 2);
                    var shell = (IShellLinkW)link;
                    var target = new StringBuilder(1024);
                    shell.GetPath(target, target.Capacity, 0, 4);
                    if (!string.Equals(target.ToString(), exe, StringComparison.OrdinalIgnoreCase)) continue;
                    var current = new StringBuilder(1024);
                    shell.GetIconLocation(current, current.Capacity, out int index);
                    if (index == 0 && string.Equals(current.ToString(), icon, StringComparison.OrdinalIgnoreCase)) continue;
                    shell.SetIconLocation(icon, 0);
                    file.Save(path, true);
                    changed++;
                }
                catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or IOException)
                {
                    // A broken shortcut, or a shared one this user may not write: left as it is.
                }
                finally
                {
                    Marshal.FinalReleaseComObject(link);
                }
            }
        return changed;
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, nint item1, nint item2);

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private sealed class ShellLink
    {
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, nint findData, uint flags);
        void GetIDList(out nint list);
        void SetIDList(nint list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder directory, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int show);
        void SetShowCmd(int show);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(nint window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
