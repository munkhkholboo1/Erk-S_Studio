using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace ErkS.Studio;

internal static class SvgIconLoader
{
    private static readonly XNamespace SvgNamespace = "http://www.w3.org/2000/svg";

    public static ImageSource? TryLoad(string? svgPath)
    {
        if (string.IsNullOrWhiteSpace(svgPath) || !File.Exists(svgPath))
        {
            return null;
        }

        try
        {
            var document = XDocument.Load(svgPath);
            var root = document.Root;
            if (root is null)
            {
                return null;
            }

            var viewBox = ReadViewBox(root);
            var group = new DrawingGroup();

            AddDrawings(root, group, Brushes.White, SvgStroke.None);
            return RenderIcon(group, viewBox ?? group.Bounds);
        }
        catch
        {
            return CreateFallbackIcon();
        }
    }

    private static ImageSource RenderIcon(DrawingGroup logoDrawing, Rect sourceBounds)
    {
        const int size = 32;
        const double padding = 2;

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var target = new Rect(padding, padding, size - (padding * 2), size - (padding * 2));
            var scale = Math.Min(target.Width / sourceBounds.Width, target.Height / sourceBounds.Height);
            var offsetX = target.X + ((target.Width - (sourceBounds.Width * scale)) / 2);
            var offsetY = target.Y + ((target.Height - (sourceBounds.Height * scale)) / 2);

            context.PushTransform(new TranslateTransform(offsetX, offsetY));
            context.PushTransform(new ScaleTransform(scale, scale));
            context.PushTransform(new TranslateTransform(-sourceBounds.X, -sourceBounds.Y));
            context.DrawDrawing(logoDrawing);
            context.Pop();
            context.Pop();
            context.Pop();
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static ImageSource CreateFallbackIcon()
    {
        const int size = 32;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var text = new FormattedText(
                "S",
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface("Segoe UI Semibold"),
                24,
                Brushes.White,
                1);

            context.DrawText(text, new Point((size - text.Width) / 2, (size - text.Height) / 2));
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>
    /// The stroke a shape inherits. The Erk-S icon set is drawn with strokes only
    /// (fill="none", stroke="currentColor" on the root), so a loader that reads
    /// only fill draws those icons as nothing at all.
    /// </summary>
    private sealed record SvgStroke(Brush? Brush, double Width, PenLineCap Cap, PenLineJoin Join)
    {
        public static SvgStroke None { get; } = new(null, 1, PenLineCap.Flat, PenLineJoin.Miter);
    }

    private static void AddDrawings(XElement element, DrawingGroup group, Brush inheritedBrush, SvgStroke inheritedStroke)
    {
        var brush = ReadFillBrush(element) ?? inheritedBrush;
        var stroke = ReadStroke(element, inheritedStroke);

        foreach (var child in element.Elements())
        {
            if (child.Name == SvgNamespace + "path")
            {
                AddPath(child, group, ReadFillBrush(child) ?? brush, ReadStroke(child, stroke));
                continue;
            }

            if (child.Name == SvgNamespace + "circle")
            {
                AddCircle(child, group, ReadFillBrush(child) ?? brush, ReadStroke(child, stroke));
                continue;
            }

            AddDrawings(child, group, brush, stroke);
        }
    }

    private static void AddPath(XElement element, DrawingGroup group, Brush brush, SvgStroke stroke)
    {
        var data = (string?)element.Attribute("d");
        if (string.IsNullOrWhiteSpace(data))
        {
            return;
        }

        var geometry = Geometry.Parse(data);
        if (geometry.CanFreeze)
        {
            geometry.Freeze();
        }

        group.Children.Add(CreateDrawing(geometry, brush, stroke));
    }

    private static void AddCircle(XElement element, DrawingGroup group, Brush brush, SvgStroke stroke)
    {
        var centerX = ReadDouble(element, "cx");
        var centerY = ReadDouble(element, "cy");
        var radius = ReadDouble(element, "r");
        if (!centerX.HasValue || !centerY.HasValue || !radius.HasValue)
        {
            return;
        }

        var geometry = new EllipseGeometry(
            new Point(centerX.Value, centerY.Value),
            radius.Value,
            radius.Value);

        if (geometry.CanFreeze)
        {
            geometry.Freeze();
        }

        group.Children.Add(CreateDrawing(geometry, brush, stroke));
    }

    private static GeometryDrawing CreateDrawing(Geometry geometry, Brush brush, SvgStroke stroke)
    {
        Pen? pen = null;
        if (stroke.Brush is not null)
        {
            pen = new Pen(stroke.Brush, stroke.Width)
            {
                StartLineCap = stroke.Cap,
                EndLineCap = stroke.Cap,
                LineJoin = stroke.Join,
            };
            if (pen.CanFreeze)
            {
                pen.Freeze();
            }
        }

        // A transparent fill under a stroke must not paint: leave it out.
        var fill = pen is not null && ReferenceEquals(brush, Brushes.Transparent) ? null : brush;
        return new GeometryDrawing(fill, pen, geometry);
    }

    private static SvgStroke ReadStroke(XElement element, SvgStroke inherited)
    {
        var result = inherited;
        var raw = ((string?)element.Attribute("stroke"))?.Trim();
        if (!string.IsNullOrWhiteSpace(raw))
        {
            result = result with { Brush = ReadStrokeBrush(raw) };
        }

        var width = ReadDouble(element, "stroke-width");
        if (width.HasValue && width.Value > 0)
        {
            result = result with { Width = width.Value };
        }

        switch (((string?)element.Attribute("stroke-linecap"))?.Trim().ToLowerInvariant())
        {
            case "round": result = result with { Cap = PenLineCap.Round }; break;
            case "square": result = result with { Cap = PenLineCap.Square }; break;
            case "butt": result = result with { Cap = PenLineCap.Flat }; break;
        }

        switch (((string?)element.Attribute("stroke-linejoin"))?.Trim().ToLowerInvariant())
        {
            case "round": result = result with { Join = PenLineJoin.Round }; break;
            case "bevel": result = result with { Join = PenLineJoin.Bevel }; break;
            case "miter": result = result with { Join = PenLineJoin.Miter }; break;
        }

        return result;
    }

    private static Brush? ReadStrokeBrush(string raw)
    {
        if (string.Equals(raw, "none", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // Icons render on Studio's dark surfaces, the same white the fill path uses.
        if (string.Equals(raw, "currentColor", StringComparison.OrdinalIgnoreCase))
        {
            return Brushes.White;
        }

        try
        {
            if (ColorConverter.ConvertFromString(raw) is not Color color)
            {
                return Brushes.White;
            }

            var brush = new SolidColorBrush(color);
            if (brush.CanFreeze)
            {
                brush.Freeze();
            }

            return brush;
        }
        catch
        {
            return Brushes.White;
        }
    }

    private static Rect? ReadViewBox(XElement root)
    {
        var raw = ((string?)root.Attribute("viewBox"))?.Trim();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var parts = raw
            .Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? value
                : double.NaN)
            .ToArray();

        return parts.Length == 4 && parts.All(value => !double.IsNaN(value))
            ? new Rect(parts[0], parts[1], parts[2], parts[3])
            : null;
    }

    private static Brush? ReadFillBrush(XElement element)
    {
        var fill = ((string?)element.Attribute("fill"))?.Trim();
        if (string.Equals(fill, "none", StringComparison.OrdinalIgnoreCase))
        {
            return Brushes.Transparent;
        }

        if (string.IsNullOrWhiteSpace(fill) || string.Equals(fill, "currentColor", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            var converted = ColorConverter.ConvertFromString(fill);
            if (converted is not Color color)
            {
                return null;
            }

            var brush = new SolidColorBrush(color);
            if (brush.CanFreeze)
            {
                brush.Freeze();
            }

            return brush;
        }
        catch
        {
            return null;
        }
    }

    private static double? ReadDouble(XElement element, string attributeName)
    {
        var raw = (string?)element.Attribute(attributeName);
        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }
}
