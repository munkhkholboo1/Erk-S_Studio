using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ErkS.Studio;

/// <summary>Choose a picture, see it, publish it for everybody. Nothing leaves this computer before «Нийтлэх».</summary>
internal sealed class StudioPosterDialog : Window
{
    internal delegate Task<StudioPoster> Publisher(string imagePath, byte[]? thumbnail, string title, string linkUrl, CancellationToken cancellationToken);

    private readonly Publisher publish;
    private readonly Image preview = new() { Stretch = Stretch.Uniform, MaxHeight = 420 };
    private readonly TextBlock hint = StudioWidgets.CreateHint("JPG, PNG эсвэл WebP, 90 МБ хүртэл. Энд чирж оруулж болно.");
    private readonly TextBox titleBox = new();
    private readonly TextBox linkBox = new();
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = StudioTheme.WarningBrush };
    private readonly Button send = StudioWidgets.CreatePrimaryButton("Нийтлэх");
    private readonly Button choose = StudioWidgets.CreateIconTextButton(StudioIcons.OpenFolder, "Зураг сонгох");
    private readonly CancellationTokenSource closing = new();
    private string path = "";
    private byte[]? thumbnail;
    private bool sending;

    public StudioPoster? Published { get; private set; }

    public StudioPosterDialog(Window? owner, Publisher publish)
    {
        this.publish = publish;
        Owner = owner;
        Title = "Постер нийтлэх";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        AllowDrop = true;
        StudioTheme.Apply(this);

        var form = new StackPanel { Margin = new Thickness(18) };
        form.Children.Add(StudioWidgets.CreateHint("Бүх хэрэглэгчийн Studio-гийн нүүр хуудсанд харагдана."));
        var place = new StackPanel();
        place.Children.Add(preview);
        hint.Margin = new Thickness(0, 8, 0, 8);
        place.Children.Add(hint);
        choose.HorizontalAlignment = HorizontalAlignment.Left;
        place.Children.Add(choose);
        form.Children.Add(new Border
        {
            Background = StudioTheme.PanelBrush,
            BorderBrush = StudioTheme.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(StudioTheme.CornerRadius),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 10, 0, 10),
            Child = place,
        });
        form.Children.Add(StudioWidgets.CreateFormRow("Гарчиг", titleBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Холбоос (заавал биш)", linkBox));
        var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        Button cancel = StudioWidgets.CreateButton("Болих");
        cancel.IsCancel = true;
        buttons.Children.Add(cancel);
        buttons.Children.Add(send);
        DockPanel.SetDock(buttons, Dock.Right);
        bottom.Children.Add(buttons);
        bottom.Children.Add(message);
        form.Children.Add(bottom);
        Content = form;

        send.IsEnabled = false;
        send.Click += async (_, _) => await SendAsync();
        choose.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Постер сонгох", Filter = "Зураг|*.jpg;*.jpeg;*.png;*.webp", CheckFileExists = true };
            if (dialog.ShowDialog(this) == true)
                Choose(dialog.FileName);
        };
        Drop += (_, args) =>
        {
            if (!sending && args.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
                Choose(files[0]);
        };
        Closed += (_, _) => closing.Cancel();
    }

    internal void Choose(string file)
    {
        string refusal = StudioPosterFile.Refusal(file);
        byte[]? small = refusal.Length > 0 ? null : StudioPosterFile.Thumbnail(file);
        // Without the small JPEG the card would be the original itself, which computers like this one cannot show.
        if (refusal.Length == 0 && small is null)
            refusal = "Энэ зургийг Windows уншиж чадсангүй. JPG эсвэл PNG болгоод сонгоно уу.";
        message.Text = refusal;
        if (refusal.Length > 0)
            return; // what was chosen before stays chosen
        path = file;
        thumbnail = small!;
        preview.Source = Picture(thumbnail);
        hint.Text = System.IO.Path.GetFileName(file);
        send.IsEnabled = true;
    }

    private async Task SendAsync()
    {
        string link = linkBox.Text.Trim();
        if (link.Length > 0 && (!Uri.TryCreate(link, UriKind.Absolute, out Uri? target) || target.Scheme is not ("https" or "http")))
        {
            message.Text = "Холбоос https://… хэлбэртэй байна.";
            return;
        }
        Busy(true);
        message.Text = "Илгээж байна…";
        try
        {
            Published = await publish(path, thumbnail, titleBox.Text.Trim(), link, closing.Token);
            if (!closing.IsCancellationRequested)
                DialogResult = true;
        }
        catch (OperationCanceledException) when (closing.IsCancellationRequested)
        {
            // closed by the person
        }
        catch (Exception exception) when (exception is StudioAccountException or HttpRequestException or OperationCanceledException or System.IO.IOException or UnauthorizedAccessException)
        {
            message.Text = exception is OperationCanceledException ? "Хугацаа хэтэрлээ. Дахин оролдоно уу." : exception.Message;
            Busy(false);
        }
    }

    private void Busy(bool busy)
    {
        sending = busy;
        send.IsEnabled = choose.IsEnabled = titleBox.IsEnabled = linkBox.IsEnabled = !busy;
    }

    private static BitmapImage Picture(byte[] bytes)
    {
        var picture = new BitmapImage();
        picture.BeginInit();
        picture.CacheOption = BitmapCacheOption.OnLoad;
        picture.StreamSource = new System.IO.MemoryStream(bytes);
        picture.EndInit();
        picture.Freeze();
        return picture;
    }
}

/// <summary>The poster large: the card's picture at once, the original over it when it has arrived.</summary>
internal sealed class StudioPosterWindow : Window
{
    public StudioPosterWindow(Window? owner, StudioPoster poster, StudioSiteImageCache images)
    {
        Owner = owner;
        Title = poster.Title.Length > 0 ? poster.Title : "Постер";
        StudioTheme.Apply(this);
        Rect screen = SystemParameters.WorkArea;
        double shape = poster is { Width: > 0, Height: > 0 } ? poster.Width / (double)poster.Height : 0.707;
        Height = Math.Min(screen.Height * 0.92, (screen.Width * 0.92 / shape) + 48);
        Width = Math.Max(360, (Height - 48) * shape);
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        var picture = new Image { Stretch = Stretch.Uniform, Source = images.Peek(poster.ThumbnailUrl) };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        Content = picture;
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == System.Windows.Input.Key.Escape)
                Close();
        };
        Loaded += async (_, _) =>
        {
            if (await images.GetAsync(poster.ImageUrl) is { } original)
                picture.Source = original;
        };
    }
}
