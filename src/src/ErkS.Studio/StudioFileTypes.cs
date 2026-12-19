using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace ErkS.Studio;

/// <summary>
/// Studio's own files in Windows: their icon (Assets/file-studio.ico), their name, and opening by double click.
/// Written by the INSTALLED Studio at its start, not by the installer alone - an update replaces files without
/// running one. Per user, like the install. Another program's claim on an extension is left as it is.
/// </summary>
internal static class StudioFileTypes
{
    /// <summary>How the path a person double-clicked reaches the app module, which signs in first.</summary>
    public const string OpenPathKey = "ErkS.Studio.OpenPath";

    private static readonly (string Extension, string ProgId, string Name)[] Types =
    [
        (".erksproject", "ErkS.Studio.Project", "Erk-S Studio төсөл"),
        (".erksalbum", "ErkS.Studio.Album", "Erk-S Studio альбум"),
    ];

    public static void RegisterInBackground()
    {
        // A development or preview copy must not take the person's files from the installed Studio.
        if (Environment.ProcessPath is not { } exe || !IsInstalled(AppContext.BaseDirectory))
            return;
        string icon = Path.Combine(AppContext.BaseDirectory, "Assets", "file-studio.ico");
        _ = Task.Run(() =>
        {
            try
            {
                using RegistryKey classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes");
                if (File.Exists(icon) && Register(classes, exe, icon))
                    SHChangeNotify(0x08000000, 0, 0, 0); // SHCNE_ASSOCCHANGED: Explorer reads the icons anew
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                StudioExitLog.Write("file types: " + exception.Message);
            }
        });
    }

    /// <summary>Returns whether anything had to be written.</summary>
    internal static bool Register(RegistryKey classes, string exe, string icon)
    {
        bool changed = false;
        foreach ((string extension, string progId, string name) in Types)
        {
            changed |= Set(classes, progId, "", name);
            changed |= Set(classes, progId + @"\DefaultIcon", "", $"\"{icon}\"");
            changed |= Set(classes, progId + @"\shell\open\command", "", $"\"{exe}\" \"%1\"");
            changed |= Set(classes, extension + @"\OpenWithProgids", progId, "");
            using RegistryKey key = classes.CreateSubKey(extension);
            if (key.GetValue("") is not string { Length: > 0 })
                changed |= Set(classes, extension, "", progId);
        }
        return changed;
    }

    private static bool Set(RegistryKey classes, string path, string name, string value)
    {
        using RegistryKey key = classes.CreateSubKey(path);
        if (key.GetValue(name) is string known && known == value)
            return false;
        key.SetValue(name, value, RegistryValueKind.String);
        return true;
    }

    private static bool IsInstalled(string folder)
    {
        using RegistryKey? entry = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Erk-S Studio");
        return entry?.GetValue("InstallLocation") is string { Length: > 0 } location &&
            Path.GetFullPath(location).TrimEnd('\\').Equals(Path.GetFullPath(folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The project or album file Studio was started with, if any.</summary>
    public static string? FileToOpen(IEnumerable<string> arguments) => arguments.FirstOrDefault(argument =>
        Types.Any(type => argument.EndsWith(type.Extension, StringComparison.OrdinalIgnoreCase)) && File.Exists(argument)) is { } path
            ? Path.GetFullPath(path)
            : null;

    /// <summary>Hands the file to the Studio already open, by the same bridge every outside caller uses.</summary>
    public static void OpenIn(int processId, string path)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", "ErkS.Studio.Bridge." + processId, PipeDirection.InOut);
            pipe.Connect(3000);
            string request = JsonSerializer.Serialize(new { id = Guid.NewGuid().ToString("N"), action = "open-project", args = new { path } });
            pipe.Write(new UTF8Encoding(false).GetBytes(request + "\n"));
            pipe.Flush();
            // The answer comes when the project is open; this start is over as soon as the request is read.
            pipe.WaitForPipeDrain();
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException)
        {
            StudioExitLog.Write("open in the running Studio: " + exception.Message);
        }
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, nint item1, nint item2);
}
