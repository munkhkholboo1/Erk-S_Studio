using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ErkS.Studio;

/// <summary>«Erk-S Studio-гийн тухай»: the lockup, the version that is installed, who made it.</summary>
internal static class StudioAboutDialog
{
    public static void Show(Window? owner)
    {
        var window = new Window
        {
            Title = "Erk-S Studio-гийн тухай",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        StudioTheme.Apply(window);
        window.Background = StudioTheme.BrandBrush;
        window.Content = BuildContent(window);
        window.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != Key.Escape)
                return;
            args.Handled = true;
            window.Close();
        };
        if (StudioDialogFront.Owner(owner) is { } shown)
            window.Owner = shown;
        StudioDialogFront.Keep(window);
        _ = window.ShowDialog();
    }

    internal static UIElement BuildContent(Window? window)
    {
        var content = new StackPanel { Margin = new Thickness(32, 30, 32, 24) };
        content.Children.Add(new Image
        {
            Source = SvgIconLoader.TryLoad(StudioWidgets.GetAssetPath("st-lockup-dark.svg")),
            Height = 52,
            HorizontalAlignment = HorizontalAlignment.Left,
        });
        content.Children.Add(Line("Зураг төслийн альбум", StudioTheme.MutedTextBrush, 22));
        content.Children.Add(Line(
            "Хувилбар " + (StudioDeltaUpdate.InstalledVersion ?? StudioReleaseInfo.ShortVersion).TrimStart('V', 'v'),
            StudioTheme.TextBrush,
            4));
        content.Children.Add(Line("Founder Munkhkholboo.E", StudioTheme.MutedTextBrush, 22));
        content.Children.Add(Line("© 2026 Erk-S", StudioTheme.FaintTextBrush, 4));
        Button close = StudioWidgets.CreateButton("Хаах");
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(0, 20, 0, 0);
        close.IsDefault = true;
        close.Click += (_, _) => window?.Close();
        content.Children.Add(close);
        return content;
    }

    private static TextBlock Line(string text, System.Windows.Media.Brush brush, double above) => new()
    {
        Text = text,
        Foreground = brush,
        Margin = new Thickness(0, above, 0, 0),
    };
}
