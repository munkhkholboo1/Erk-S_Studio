using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace ErkS.Studio;

/// <summary>The icon pack's names - Assets/icon-&lt;name&gt;.svg («Erk-S иконы багц», Studio).</summary>
internal static class StudioIcons
{
    public const string Home = "home";
    public const string Computer = "computer";
    public const string Cloud = "cloud";
    public const string Project = "project";
    public const string Company = "company";
    public const string Info = "info";
    public const string Participants = "participants";
    public const string Sources = "sources";
    public const string Album = "album";
    public const string Portfolio = "portfolio";
    public const string Board = "board";
    public const string Survey = "survey";
    public const string Research = "research";
    public const string Records = "records";
    public const string Report = "report";
    public const string Archive = "archive";
    public const string Notification = "notification";
    public const string Chat = "chat";
    public const string CloudSync = "cloud-sync";
    public const string Update = "update";
    public const string Add = "add";
    public const string NewProject = "new-project";
    public const string Edit = "edit";
    public const string Save = "save";
    public const string Cancel = "cancel";
    public const string Close = "close";
    public const string Remove = "remove";
    public const string MoveUp = "move-up";
    public const string MoveDown = "move-down";
    public const string Confirm = "confirm";
    public const string Refresh = "refresh";
    public const string Search = "search";
    public const string Expand = "expand";
    public const string ProjectActions = "project-actions";
    public const string AddFile = "add-file";
    public const string Relink = "relink";
    public const string OpenSource = "open-source";
    public const string OpenFolder = "open-folder";
    public const string Attach = "attach";
    public const string SaveAttachment = "save-attachment";
    public const string View = "view";
    public const string AddToSheet = "add-to-sheet";
    public const string RemoveFromSheet = "remove-from-sheet";
    public const string BuildingGroup = "building-group";
    public const string CompanyLibrary = "company-library";
    public const string LocationMap = "location-map";
    public const string TopInfo = "top-info";
    public const string GeneralPartInfo = "gp-info";
    public const string GeneralPartLayout = "gp-layout";
    public const string MemberList = "member-list";
    public const string ListView = "list-view";
    public const string ThumbnailView = "thumbnail-view";
    public const string Pan = "pan";
    public const string LocationMarker = "location-marker";
    public const string Distance = "distance";
    public const string Radius = "radius";

    public static string AssetPath(string name) => StudioWidgets.GetAssetPath("icon-" + name + ".svg");
}

/// <summary>
/// One icon of the pack: the body in the colour of the text around it, the accent in the brand orange.
/// Follows the inherited foreground, so a state that recolours a button's text recolours its icon.
/// </summary>
internal sealed class StudioIcon : FrameworkElement
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(string), typeof(StudioIcon),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(StudioIcon),
        new FrameworkPropertyMetadata(StudioTheme.TextBrush, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>One colour throughout: on a filled (primary, selected) button, and where the colour itself is the signal.</summary>
    public static readonly DependencyProperty MonochromeProperty = DependencyProperty.RegisterAttached(
        "Monochrome", typeof(bool), typeof(StudioIcon),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public StudioIcon()
    {
        Width = 18;
        Height = 18;
        IsHitTestVisible = false;
        VerticalAlignment = VerticalAlignment.Center;
    }

    public StudioIcon(string icon, double size)
        : this()
    {
        Icon = icon;
        Width = size;
        Height = size;
    }

    public string Icon
    {
        get => (string)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public static bool GetMonochrome(DependencyObject element) => (bool)element.GetValue(MonochromeProperty);

    public static void SetMonochrome(DependencyObject element, bool value) => element.SetValue(MonochromeProperty, value);

    protected override void OnRender(DrawingContext context)
    {
        if (string.IsNullOrEmpty(Icon) || SvgIconLoader.TryRead(StudioIcons.AssetPath(Icon)) is not { } document)
            return;
        double scale = Math.Min(ActualWidth / document.ViewBox.Width, ActualHeight / document.ViewBox.Height);
        if (scale <= 0)
            return;
        bool monochrome = GetMonochrome(this);
        context.PushTransform(new TranslateTransform(
            (ActualWidth - (document.ViewBox.Width * scale)) / 2,
            (ActualHeight - (document.ViewBox.Height * scale)) / 2));
        context.PushTransform(new ScaleTransform(scale, scale));
        context.PushTransform(new TranslateTransform(-document.ViewBox.X, -document.ViewBox.Y));
        foreach (SvgShape shape in document.Shapes)
        {
            SvgShape painted = shape.Accent && monochrome ? shape with { Stroke = null } : shape;
            context.DrawGeometry(painted.Filled ? painted.Fill ?? Foreground : null, SvgIconLoader.PenOf(painted, Foreground), painted.Geometry);
        }
        context.Pop();
        context.Pop();
        context.Pop();
    }
}
