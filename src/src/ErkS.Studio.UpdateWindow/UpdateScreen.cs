using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace ErkS.Studio.UpdateUi;

internal enum UpdateStep
{
    Check,
    Download,
    Install,
    Done,
}

internal enum UpdateAnswer
{
    Now,
    Tomorrow,
    Skip,
}

/// <summary>
/// The update window's face (brand kit, updater/): four steps on top, one state under them, at the kit's own
/// coordinates. Compiled into Studio (checking, choice, download) and into the small program that shows the
/// rest while Studio is closed (installing, done), so both are one window to the person.
/// </summary>
internal sealed class UpdateScreen : Canvas
{
    public const double DesignWidth = 880;
    public const double DesignHeight = 540;
    private const double LeftEdge = 70;
    private const double TextWidth = 370;

    private static readonly Brush Ink = Frozen(0x0B, 0x12, 0x20);
    private static readonly Brush White = Frozen(0xEC, 0xEF, 0xF4);
    private static readonly Brush Muted = Frozen(0xA8, 0xAF, 0xBC);
    private static readonly Brush Faint = Frozen(0x84, 0x8C, 0x9C);
    private static readonly Brush Ring = Frozen(0x5E, 0x67, 0x78);
    private static readonly Brush Line = Frozen(0x26, 0x2C, 0x38);
    private static readonly Brush Track = Frozen(0x22, 0x28, 0x34);
    private static readonly Brush Orange = Frozen(0xF0, 0x70, 0x30);
    private static readonly Brush Red = Frozen(0xF2, 0x6B, 0x6B);

    private readonly ResourceDictionary styles = LoadStyles();
    private readonly FontFamily font;
    private readonly Canvas steps = new();
    private readonly Canvas body = new();
    private readonly StackPanel buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

    private Rectangle? bar;
    private TextBlock? percentText;
    private TextBlock? sizeText;
    private TextBlock? speedText;
    private TextBlock? leftText;
    private RadioButton? tomorrow;
    private RadioButton? skip;
    private CheckBox? closeFirst;

    public UpdateScreen(FontFamily font)
    {
        this.font = font;
        Width = DesignWidth;
        Height = DesignHeight;
        Children.Add(Shape(UpdateFrame.Panel, Ink));
        var mark = new TransformGroup();
        mark.Children.Add(new ScaleTransform(UpdateFrame.MarkScale, UpdateFrame.MarkScale));
        mark.Children.Add(new TranslateTransform(UpdateFrame.MarkX, UpdateFrame.MarkY));
        Children.Add(Shape(UpdateFrame.Mark, White, mark));
        Children.Add(Shape(UpdateFrame.MarkDot, Orange, mark));
        Children.Add(Shape(UpdateFrame.WordErkS, White));
        Children.Add(Shape(UpdateFrame.WordDash, Orange));
        Children.Add(Shape(UpdateFrame.WordStudio, Muted));
        double x = LeftEdge + Write(this, "Founder", LeftEdge, 490, 11, FontWeights.SemiBold, Faint) + 4;
        x += Write(this, "Munkhkholboo.E", x, 490, 11, FontWeights.ExtraBold, Muted) + 14;
        Write(this, "© 2026 Erk-S", x, 490, 11, FontWeights.SemiBold, Ring);
        Children.Add(steps);
        Children.Add(body);
        var row = new Grid { Width = TextWidth, Height = 36 };
        row.Children.Add(buttons);
        Place(this, row, LeftEdge, 432);
    }

    public UpdateAnswer Answer =>
        skip?.IsChecked == true ? UpdateAnswer.Skip : tomorrow?.IsChecked == true ? UpdateAnswer.Tomorrow : UpdateAnswer.Now;

    public bool CloseStudio => closeFirst?.IsChecked != false;

    public void ShowChecking(string current, Action close)
    {
        Begin(UpdateStep.Check);
        Title("Шинэчлэлт шалгаж байна…");
        Write(body, "Одоогийн хувилбар " + current, LeftEdge, 276, 13, FontWeights.SemiBold, Muted);
        Bar(292, null);
        Write(body, "erk-s.mn-ээс шинэ хувилбар хайж байна.", LeftEdge, 322, 12, FontWeights.SemiBold, Faint);
        AddButton("Хаах", false, 100, close);
    }

    public void ShowLatest(string current, Action close)
    {
        Begin(UpdateStep.Done, finished: true);
        Badge(Orange, good: true);
        Title("Хамгийн сүүлийн хувилбар", 114);
        Wrapped("Erk-S Studio " + current + " ажиллаж байна. Шинэчлэх зүйл алга.", 276, 13, Muted, 2);
        AddButton("Хаах", false, 100, close);
    }

    /// <param name="size">«25.8 МБ», «татагдсан», or empty when it is not known.</param>
    public void ShowAvailable(string current, string version, string size, string notes, bool required, Action next)
    {
        Begin(UpdateStep.Download);
        double x = LeftEdge + Write(body, current, LeftEdge, 250, 22, FontWeights.ExtraBold, Muted) + 10;
        body.Children.Add(Stroke(string.Format(CultureInfo.InvariantCulture, "M{0},242 h20 m-6,-6 l6,6 l-6,6", x), Orange, 2.4));
        x += 32;
        x += Write(body, version, x, 250, 22, FontWeights.ExtraBold, White) + 9;
        if (size.Length > 0)
            Write(body, "· " + size, x, 250, 13, FontWeights.SemiBold, Faint);
        Bullets(NoteLines(notes, 2), 276, 20, Muted, notes);
        Place(body, new Rectangle { Width = TextWidth, Height = 1, Fill = Line }, LeftEdge, 312);

        RadioButton now = Choice("Одоо шинэчлэх", "", 333);
        now.IsChecked = true;
        tomorrow = Choice("Дараа сануулах", "(маргааш)", 357);
        skip = Choice("Энэ хувилбарыг алгасах", "", 381);
        tomorrow.IsEnabled = skip.IsEnabled = !required;
        closeFirst = new CheckBox
        {
            Content = "Erk-S Studio-г хаагаад шинэчлэх",
            Style = (Style)styles["Check"],
            FontFamily = font,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Muted,
            IsChecked = true,
            ToolTip = "Сонгохгүй бол татаад, Studio-г өөрөө хаахад суулгана.",
        };
        Place(body, closeFirst, LeftEdge, 398);
        CheckBox close = closeFirst;
        now.Checked += (_, _) => close.IsEnabled = true;
        now.Unchecked += (_, _) => close.IsEnabled = false;
        if (required)
            Write(body, "Зайлшгүй шинэчлэлт", LeftEdge, 455, 12, FontWeights.SemiBold, Orange);
        AddButton("Үргэлжлүүлэх", true, 140, next);
    }

    public void ShowDownloading(string version, Action cancel, Action pause)
    {
        BeginDownload(version + " хувилбарыг татаж байна");
        AddButton("Цуцлах", false, 100, cancel);
        AddButton("Түр зогсоох", false, 120, pause);
    }

    public void ShowPaused(string version, double? percent, string size, Action cancel, Action resume)
    {
        BeginDownload(version + " татахыг түр зогсоолоо");
        Progress(percent ?? 0, size, "", "");
        AddButton("Цуцлах", false, 100, cancel);
        AddButton("Үргэлжлүүлэх", true, 140, resume);
    }

    /// <summary>A null percent: how much is left is not known.</summary>
    public void Progress(double? percent, string size, string speed, string left)
    {
        if (percentText is null || sizeText is null || speedText is null || leftText is null)
            return;
        percentText.Text = percent is { } value ? Whole(value) + "%" : "…";
        SetBar(percent);
        sizeText.Text = Or(size);
        speedText.Text = Or(speed);
        leftText.Text = Or(left);
    }

    /// <param name="phase">0 checking the files, 1 waiting for Studio to close, 2 replacing, 3 opening again.</param>
    public void ShowInstalling(string version, int phase, double? percent)
    {
        Begin(UpdateStep.Install);
        Title(version + " хувилбарыг суулгаж байна");
        string[] done = { "Татсан файлыг шалгасан", "Erk-S Studio-г хаасан", "Файлуудыг сольсон", "Erk-S Studio-г нээсэн" };
        string[] now = { "Татсан файлыг шалгаж байна", "Erk-S Studio-г хааж байна", "Файлуудыг сольж байна", "Erk-S Studio-г дахин нээж байна" };
        string[] later = { "Татсан файлыг шалгах", "Erk-S Studio-г хаах", "Файлуудыг солих", "Erk-S Studio-г дахин нээх" };
        for (int index = 0; index < 4; index++)
        {
            double y = 281 + index * 26;
            bool here = index == phase;
            if (index < phase)
                body.Children.Add(Tick(LeftEdge + 1, y, 12, Orange, 2));
            else
                Circle(body, LeftEdge + 7, y, here ? 5.5 : 4.5, null, here ? Orange : Ring, here ? 2 : 1.5);
            string text = index < phase ? done[index] : here ? now[index] : later[index];
            if (here && phase == 2 && percent is { } value)
                text += " · " + Whole(value) + "%";
            Write(body, text, 94, y + 4.6, 13, here ? FontWeights.ExtraBold : FontWeights.SemiBold, index < phase ? Muted : here ? White : Faint);
        }
        Bar(394, phase < 2 ? null : phase > 2 ? 100 : percent);
        Write(body, "Энэ алхмыг зогсоох боломжгүй.", LeftEdge, 418, 11, FontWeights.SemiBold, Faint);
    }

    public void ShowDone(string version, string notes, Action close, Action? open)
    {
        Begin(UpdateStep.Done, finished: true);
        Badge(Orange, good: true);
        Title(version + " хувилбар суулаа", 114);
        List<string> lines = NoteLines(notes, 5);
        if (lines.Count > 0)
        {
            Write(body, "Юу өөрчлөгдсөн", LeftEdge, 288, 13, FontWeights.SemiBold, Muted);
            Bullets(lines, 312, 22, White, notes);
        }
        AddButton("Хаах", false, 100, close);
        if (open is not null)
            AddButton("Одоо нээх", true, 120, open);
    }

    public void ShowFailed(UpdateStep step, string title, string reason, string detail, Action close, string actionText, Action action)
    {
        Begin(step, failed: true);
        Badge(Red, good: false);
        Title(title, 114);
        double y = 276 + Wrapped(reason, 276, 13, Muted, 3) + 4;
        Wrapped(detail, y, 12, Faint, 4);
        AddButton("Хаах", false, 100, close);
        AddButton(actionText, true, 140, action);
    }

    /// <summary>The release notes as short lines: the «- » items, or every line when there are none.</summary>
    internal static List<string> NoteLines(string? notes, int count)
    {
        List<string> lines = (notes ?? "").Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
        List<string> items = lines
            .Where(line => line[0] == '-' || line[0] == '•' || line[0] == '*')
            .Select(line => line.Substring(1).Trim())
            .Where(line => line.Length > 0)
            .ToList();
        return (items.Count > 0 ? items : lines).Take(count).ToList();
    }

    /// <summary>The shaped, frameless window the screen lives in: dragged by its panel, nothing drawn around it.</summary>
    public static void Dress(Window window, UpdateScreen screen)
    {
        window.Title = "Erk-S Studio шинэчлэлт";
        window.WindowStyle = WindowStyle.None;
        window.AllowsTransparency = true;
        window.Background = Brushes.Transparent;
        window.ResizeMode = ResizeMode.NoResize;
        window.Width = DesignWidth;
        window.Height = DesignHeight;
        window.UseLayoutRounding = true;
        window.Content = screen;
        window.MouseLeftButtonDown += (_, args) =>
        {
            if (args.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
                window.DragMove();
        };
    }

    private void BeginDownload(string title)
    {
        Begin(UpdateStep.Download);
        Title(title);
        percentText = Text("0%", 40, FontWeights.ExtraBold, White);
        PlaceText(body, percentText, LeftEdge, 299);
        Bar(314, 0);
        sizeText = Row("Хэмжээ", 346);
        speedText = Row("Хурд", 366);
        leftText = Row("Үлдсэн хугацаа", 386);
    }

    private TextBlock Row(string label, double baseline)
    {
        Write(body, label, LeftEdge, baseline, 12, FontWeights.SemiBold, Faint);
        TextBlock value = Text("—", 12, FontWeights.SemiBold, Muted);
        PlaceText(body, value, 190, baseline);
        return value;
    }

    private void Begin(UpdateStep current, bool finished = false, bool failed = false)
    {
        body.Children.Clear();
        buttons.Children.Clear();
        steps.Children.Clear();
        bar = null;
        percentText = sizeText = speedText = leftText = null;
        tomorrow = skip = null;
        closeFirst = null;
        string[] names = { "Шалгах", "Татах", "Суулгах", "Дуусах" };
        double x = 78;
        for (int index = 0; index < names.Length; index++)
        {
            bool past = index < (int)current || (finished && index == (int)current);
            bool here = !past && index == (int)current;
            Brush colour = failed && here ? Red : Orange;
            if (past)
            {
                Circle(steps, x, 202, 8, Orange, null, 0);
                steps.Children.Add(Tick(x - 3.5, 202, 7, Ink, 1.8));
            }
            else
            {
                Circle(steps, x, 202, 7, null, here ? colour : Ring, here ? 2 : 1.5);
                if (here)
                    Circle(steps, x, 202, 3, colour, null, 0);
            }
            double end = x + 14 + Write(steps, names[index], x + 14, 206.5, 12, here ? FontWeights.ExtraBold : FontWeights.SemiBold, here ? White : past ? Muted : Faint);
            if (index == names.Length - 1)
                break;
            Place(steps, new Rectangle { Width = 14, Height = 1.5, Fill = past ? Orange : Ring }, end + 8, 201.25);
            x = end + 38;
        }
    }

    private void Title(string text, double x = LeftEdge) => Write(body, text, x, 250, 17, FontWeights.ExtraBold, White);

    private void Badge(Brush colour, bool good)
    {
        Circle(body, 86, 244, 16, colour, null, 0);
        if (good)
        {
            body.Children.Add(Tick(78.5, 244, 15, Ink, 3));
            return;
        }
        Place(body, new Rectangle { Width = 3, Height = 12, RadiusX = 1.5, RadiusY = 1.5, Fill = Ink }, 84.5, 235);
        Circle(body, 86, 251.5, 1.8, Ink, null, 0);
    }

    private void Bullets(List<string> lines, double baseline, double step, Brush colour, string full)
    {
        for (int index = 0; index < lines.Count; index++)
        {
            double y = baseline + index * step;
            Circle(body, 74, y - 4, 2.6, Orange, null, 0);
            TextBlock text = Text(lines[index], 13, FontWeights.SemiBold, colour);
            text.MaxWidth = TextWidth - 14;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            text.ToolTip = full.Trim();
            PlaceText(body, text, 84, y);
        }
    }

    private void Bar(double top, double? percent)
    {
        Place(body, new Rectangle { Width = TextWidth, Height = 6, RadiusX = 3, RadiusY = 3, Fill = Track }, LeftEdge, top);
        bar = new Rectangle { Height = 6, RadiusX = 3, RadiusY = 3, Fill = Orange };
        Place(body, bar, LeftEdge, top);
        SetBar(percent);
    }

    private void SetBar(double? percent)
    {
        if (bar is null)
            return;
        if (percent is { } value)
        {
            bar.BeginAnimation(LeftProperty, null);
            SetLeft(bar, LeftEdge);
            bar.Width = Math.Max(6, TextWidth * Math.Max(0, Math.Min(100, value)) / 100);
            return;
        }
        if (bar.HasAnimatedProperties)
            return;
        bar.Width = 110;
        bar.BeginAnimation(LeftProperty, new DoubleAnimation(LeftEdge, LeftEdge + TextWidth - 110, TimeSpan.FromSeconds(1.1))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        });
    }

    private RadioButton Choice(string text, string hint, double centre)
    {
        var words = new TextBlock { FontFamily = font, FontSize = 13, FontWeight = FontWeights.SemiBold };
        words.Inlines.Add(text);
        if (hint.Length > 0)
            words.Inlines.Add(new System.Windows.Documents.Run("  " + hint) { FontSize = 11.5, Foreground = Faint });
        var choice = new RadioButton { Content = words, Style = (Style)styles["Choice"], Foreground = Muted, GroupName = "update-answer" };
        Place(body, choice, LeftEdge, centre - 10);
        return choice;
    }

    private void AddButton(string text, bool primary, double width, Action click)
    {
        var button = new Button
        {
            Content = text,
            Width = width,
            Height = 36,
            Margin = new Thickness(buttons.Children.Count == 0 ? 0 : 10, 0, 0, 0),
            Style = (Style)styles[primary ? "Primary" : "Secondary"],
            FontFamily = font,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            IsDefault = primary,
        };
        button.Click += (_, _) => click();
        buttons.Children.Add(button);
    }

    private double Wrapped(string text, double top, double size, Brush brush, int lines)
    {
        TextBlock block = Text(text, size, FontWeights.SemiBold, brush);
        block.Width = TextWidth;
        block.TextWrapping = TextWrapping.Wrap;
        block.TextTrimming = TextTrimming.CharacterEllipsis;
        block.LineHeight = size + 7;
        block.MaxHeight = lines * block.LineHeight;
        block.ToolTip = text;
        Place(body, block, LeftEdge, top);
        block.Measure(new Size(TextWidth, double.PositiveInfinity));
        return block.DesiredSize.Height;
    }

    private static string Or(string value) => value.Length == 0 ? "—" : value;

    private static string Whole(double value) => Math.Floor(value).ToString("0", CultureInfo.InvariantCulture);

    private TextBlock Text(string text, double size, FontWeight weight, Brush brush) =>
        new() { Text = text, FontFamily = font, FontSize = size, FontWeight = weight, Foreground = brush };

    private double Write(Canvas where, string text, double x, double baseline, double size, FontWeight weight, Brush brush)
    {
        TextBlock block = Text(text, size, weight, brush);
        PlaceText(where, block, x, baseline);
        block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return block.DesiredSize.Width;
    }

    private void PlaceText(Canvas where, TextBlock block, double x, double baseline) =>
        Place(where, block, x, baseline - font.Baseline * block.FontSize);

    private static void Place(Canvas where, UIElement element, double x, double y)
    {
        SetLeft(element, x);
        SetTop(element, y);
        where.Children.Add(element);
    }

    private static void Circle(Canvas where, double x, double y, double radius, Brush? fill, Brush? stroke, double thickness)
    {
        double outer = radius + thickness / 2;
        Place(where, new Ellipse { Width = outer * 2, Height = outer * 2, Fill = fill, Stroke = stroke, StrokeThickness = thickness }, x - outer, y - outer);
    }

    private static Path Tick(double x, double middle, double width, Brush brush, double thickness) =>
        Stroke(string.Format(CultureInfo.InvariantCulture, "M{0},{1} l{2},{2} l{3},{4}", x, middle, width * 0.34, width * 0.66, -width * 0.7), brush, thickness);

    private static Path Stroke(string data, Brush brush, double thickness) => new()
    {
        Data = Geometry.Parse(data),
        Stroke = brush,
        StrokeThickness = thickness,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
    };

    private static Path Shape(string data, Brush fill, Transform? transform = null) =>
        new() { Data = Geometry.Parse("F1 " + data), Fill = fill, RenderTransform = transform ?? Transform.Identity };

    private static SolidColorBrush Frozen(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static ResourceDictionary LoadStyles() => (ResourceDictionary)XamlReader.Parse("""
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Style x:Key="Secondary" TargetType="Button">
            <Setter Property="Background" Value="#1A1F2A"/><Setter Property="BorderBrush" Value="#262C38"/>
            <Setter Property="Foreground" Value="#ECEFF4"/><Setter Property="Cursor" Value="Hand"/>
            <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
              <Border x:Name="B" CornerRadius="6" BorderThickness="1" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}">
                <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="B" Property="Opacity" Value="0.88"/></Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="B" Property="BorderBrush" Value="#A8AFBC"/></Trigger>
                <Trigger Property="IsEnabled" Value="False"><Setter TargetName="B" Property="Opacity" Value="0.45"/></Trigger>
              </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
          </Style>
          <Style x:Key="Primary" TargetType="Button" BasedOn="{StaticResource Secondary}">
            <Setter Property="Background" Value="#C2410C"/><Setter Property="BorderBrush" Value="#C2410C"/><Setter Property="Foreground" Value="White"/>
          </Style>
          <Style x:Key="Choice" TargetType="RadioButton">
            <Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{x:Null}"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="RadioButton">
              <StackPanel Orientation="Horizontal" Background="Transparent" Height="20">
                <Grid Width="16" Height="16" Margin="0,0,8,0">
                  <Ellipse x:Name="R" Fill="#0F131A" Stroke="#5E6778" StrokeThickness="1.6"/>
                  <Ellipse x:Name="D" Width="7.2" Height="7.2" Fill="#F07030" Visibility="Hidden"/></Grid>
                <ContentPresenter VerticalAlignment="Center"/></StackPanel>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="R" Property="Stroke" Value="#A8AFBC"/></Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="R" Property="Stroke" Value="#ECEFF4"/></Trigger>
                <Trigger Property="IsChecked" Value="True"><Setter TargetName="R" Property="Stroke" Value="#F07030"/><Setter TargetName="D" Property="Visibility" Value="Visible"/></Trigger>
                <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.4"/></Trigger>
              </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
          </Style>
          <Style x:Key="Check" TargetType="CheckBox">
            <Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{x:Null}"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="CheckBox">
              <StackPanel Orientation="Horizontal" Background="Transparent" Height="20">
                <Grid Width="16" Height="16" Margin="0,0,10,0">
                  <Border x:Name="R" CornerRadius="3" Background="#0F131A" BorderBrush="#5E6778" BorderThickness="1.6"/>
                  <Path x:Name="T" Data="M4,8.5 l3,3 l5.5,-6" Stroke="White" StrokeThickness="2" StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round" Visibility="Hidden"/></Grid>
                <ContentPresenter VerticalAlignment="Center"/></StackPanel>
              <ControlTemplate.Triggers>
                <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="R" Property="BorderBrush" Value="#ECEFF4"/></Trigger>
                <Trigger Property="IsChecked" Value="True"><Setter TargetName="R" Property="Background" Value="#C2410C"/><Setter TargetName="R" Property="BorderBrush" Value="#C2410C"/><Setter TargetName="T" Property="Visibility" Value="Visible"/></Trigger>
                <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.4"/></Trigger>
              </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
          </Style>
        </ResourceDictionary>
        """);
}
