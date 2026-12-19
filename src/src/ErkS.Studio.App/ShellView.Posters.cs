using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ErkS.Studio;

/// <summary>
/// The announcement at the top of the home page's side column. Everybody sees the picture; only an account the
/// server says may publish sees the two small buttons on it. With no poster there is no card.
/// </summary>
internal sealed partial class ShellView
{
    private readonly StudioSiteImageCache posterImages = new();
    private readonly StackPanel homePosterCard = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 16), MaxWidth = 480 };
    private List<StudioPoster> homePosters = [];
    private int homePosterIndex;
    private bool mayPublishPosters;
    private string posterRightsFor = "";
    private bool posterBusy;

    private void ShowHomePosters(IEnumerable<StudioPoster> posters)
    {
        homePosters = posters.Where(poster => poster.Id.Length > 0 && poster.ImageUrl.Length > 0).ToList();
        homePosterIndex = 0;
        RefreshHomePosterCard();
    }

    /// <summary>Asked once for each account that signs in; signed out nobody may publish.</summary>
    private async Task RefreshPosterRightsAsync()
    {
        string email = account.Current?.Email ?? "";
        if (email.Equals(posterRightsFor, StringComparison.OrdinalIgnoreCase))
            return;
        posterRightsFor = email;
        mayPublishPosters = false;
        RefreshHomePosterCard();
        if (email.Length == 0)
            return;
        try
        {
            StudioPosterRights rights = await account.GetPosterRightsAsync();
            if (!email.Equals(account.Current?.Email ?? "", StringComparison.OrdinalIgnoreCase))
                return;
            mayPublishPosters = rights.CanPublish;
            if (rights.CanPublish)
                ShowHomePosters(rights.Posters);
        }
        catch (Exception exception) when (exception is StudioAccountException or HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            // A server without posters, or none reached: the page is as it is for everybody else.
        }
    }

    private void RefreshHomePosterCard()
    {
        homePosterCard.Children.Clear();
        homePosterCard.Visibility = homePosters.Count > 0 || mayPublishPosters ? Visibility.Visible : Visibility.Collapsed;
        if (homePosters.Count == 0)
        {
            if (mayPublishPosters)
            {
                Button first = StudioWidgets.CreateIconTextButton(StudioIcons.Add, "Постер нийтлэх", "Бүх хэрэглэгчийн нүүр хуудсанд харагдана");
                first.Margin = new Thickness(0);
                first.Click += (_, _) => PublishPoster();
                homePosterCard.Children.Add(first);
            }
            return;
        }

        homePosterIndex = Math.Clamp(homePosterIndex, 0, homePosters.Count - 1);
        StudioPoster poster = homePosters[homePosterIndex];
        string name = poster.Title.Length > 0 ? poster.Title : "Постер";
        var picture = new Image { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        var frame = new Border
        {
            Background = StudioTheme.PanelBrush,
            Cursor = Cursors.Hand,
            Focusable = true,
            Child = picture,
            ToolTip = name,
        };
        System.Windows.Automation.AutomationProperties.SetName(frame, name);
        frame.SizeChanged += (_, args) =>
        {
            // The place is kept in the picture's own shape while it is on its way, so nothing jumps.
            if (picture.Source is null && poster is { Width: > 0, Height: > 0 })
                frame.MinHeight = args.NewSize.Width * poster.Height / poster.Width;
            frame.Clip = new RectangleGeometry(new Rect(args.NewSize), 10, 10);
        };
        frame.MouseLeftButtonUp += (_, _) => OpenPoster(poster);
        frame.KeyDown += (_, args) =>
        {
            if (args.Key is not (Key.Enter or Key.Space))
                return;
            args.Handled = true;
            OpenPoster(poster);
        };

        var layers = new Grid();
        layers.Children.Add(frame);
        if (mayPublishPosters)
        {
            var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8) };
            tools.Children.Add(PosterTool(StudioIcons.Add, "Шинэ постер нийтлэх", PublishPoster));
            tools.Children.Add(PosterTool(StudioIcons.Remove, "Энэ постерыг нүүрнээс авах", () => _ = RemovePosterAsync(poster)));
            layers.Children.Add(tools);
        }
        homePosterCard.Children.Add(layers);
        if (homePosters.Count > 1)
            homePosterCard.Children.Add(PosterDots());
        _ = FillPosterPictureAsync(poster, picture, frame);
    }

    private async Task FillPosterPictureAsync(StudioPoster poster, Image picture, Border frame)
    {
        ImageSource? image = poster.ThumbnailUrl.Length > 0 ? await posterImages.GetAsync(poster.ThumbnailUrl) : null;
        image ??= await posterImages.GetAsync(poster.ImageUrl);
        if (image is not null)
        {
            picture.Source = image;
            frame.MinHeight = 0;
            return;
        }
        // A picture that cannot be had is not an empty box on everybody's page.
        if (!mayPublishPosters && homePosters.Remove(poster))
            RefreshHomePosterCard();
    }

    private UIElement PosterDots()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        for (int index = 0; index < homePosters.Count; index++)
        {
            int target = index;
            bool current = index == homePosterIndex;
            double size = current ? 9 : 7;
            var dot = new Button
            {
                Content = new Ellipse { Width = size, Height = size, Fill = current ? new SolidColorBrush(StudioTheme.BrandAccentColor) : StudioTheme.FaintTextBrush },
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(5),
                MinWidth = 0,
                MinHeight = 0,
                ToolTip = homePosters[index].Title.Length > 0 ? homePosters[index].Title : $"Постер {index + 1}",
            };
            dot.Click += (_, _) =>
            {
                homePosterIndex = target;
                RefreshHomePosterCard();
            };
            row.Children.Add(dot);
        }
        return row;
    }

    private static Button PosterTool(string icon, string tooltip, Action click)
    {
        var button = new Button
        {
            Content = new StudioIcon(icon, 16),
            ToolTip = tooltip,
            Width = 30,
            Height = 30,
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(0),
            Margin = new Thickness(6, 0, 0, 0),
            Background = CreateFrozen(Color.FromArgb(225, 0x0B, 0x12, 0x20)),
        };
        button.Click += (_, _) => click();
        return button;
    }

    private void OpenPoster(StudioPoster poster)
    {
        if (poster.LinkUrl.Length > 0)
            OpenExternal(poster.LinkUrl);
        else
            new StudioPosterWindow(Window.GetWindow(Root), poster, posterImages).Show();
    }

    private void PublishPoster()
    {
        if (posterBusy)
            return;
        posterBusy = true;
        try
        {
            var dialog = new StudioPosterDialog(Window.GetWindow(Root), account.PublishPosterAsync);
            if (dialog.ShowDialog() != true || dialog.Published is not { } poster)
                return;
            homePosters.RemoveAll(item => item.Id == poster.Id);
            homePosters.Insert(0, poster);
            homePosterIndex = 0;
            RefreshHomePosterCard();
            SetStatus("Постер нийтлэгдлээ. Бусдад Studio-г дараагийн удаа нээхэд харагдана.");
        }
        finally
        {
            posterBusy = false;
        }
    }

    private async Task RemovePosterAsync(StudioPoster poster)
    {
        if (posterBusy || StudioMessageDialog.Show(
                Window.GetWindow(Root),
                (poster.Title.Length > 0 ? $"«{poster.Title}» постерыг" : "Энэ постерыг") + " бүх хэрэглэгчийн нүүр хуудаснаас авах уу?",
                "Постер авах",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Warning) != MessageBoxResult.OK)
        {
            return;
        }
        posterBusy = true;
        try
        {
            await account.DeletePosterAsync(poster.Id);
            homePosters.Remove(poster);
            RefreshHomePosterCard();
            SetStatus("Постер нүүр хуудаснаас авагдлаа.");
        }
        catch (Exception exception) when (exception is StudioAccountException or HttpRequestException or OperationCanceledException)
        {
            StudioMessageDialog.Show(Window.GetWindow(Root), "Постер авагдсангүй: " + exception.Message, "Постер авах");
        }
        finally
        {
            posterBusy = false;
        }
    }
}
