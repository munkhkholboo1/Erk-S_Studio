using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace ErkS.Studio;

/// <summary>One shape of an SVG asset. A null brush means «the colour of the text around it» (currentColor).</summary>
internal sealed record SvgShape(Geometry Geometry, bool Filled, Brush? Fill, bool Stroked, Brush? Stroke, double StrokeWidth, bool Accent);

internal sealed record SvgDocument(Rect ViewBox, IReadOnlyList<SvgShape> Shapes);

/// <summary>
/// Reads the SVG the brand kit and the icon pack are made of: paths and circles, filled or stroked,
/// with group transforms. Drawn as vectors, so the same file is sharp at 14 px and on a 4K screen.
/// Compiled into the host as well (title bar), which may not depend on the app module.
/// </summary>
internal static class SvgIconLoader
{
    private static readonly ConcurrentDictionary<string, SvgDocument?> Documents = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The file as a picture in its own colours; null when it is missing or cannot be read.</summary>
    public static ImageSource? TryLoad(string? svgPath)
    {
        SvgDocument? document = TryRead(svgPath);
        if (document is null)
            return null;

        var group = new DrawingGroup();
        // The view box itself, so the picture keeps the margins the file was drawn with.
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(document.ViewBox)));
        foreach (SvgShape shape in document.Shapes)
            group.Children.Add(new GeometryDrawing(shape.Filled ? shape.Fill ?? Brushes.White : null, PenOf(shape, Brushes.White), shape.Geometry));
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    public static SvgDocument? TryRead(string? svgPath)
    {
        if (string.IsNullOrWhiteSpace(svgPath))
            return null;
        return Documents.GetOrAdd(svgPath, static path =>
        {
            try
            {
                return File.Exists(path) ? Read(XDocument.Load(path)) : null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Xml.XmlException or FormatException)
            {
                return null;
            }
        });
    }

    public static Pen? PenOf(SvgShape shape, Brush current)
    {
        if (!shape.Stroked)
            return null;
        var pen = new Pen(shape.Stroke ?? current, shape.StrokeWidth)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        if (pen.CanFreeze)
            pen.Freeze();
        return pen;
    }

    private static SvgDocument? Read(XDocument document)
    {
        if (document.Root is not { } root)
            return null;
        var shapes = new List<SvgShape>();
        AddShapes(root, new Style("", "", 1), Matrix.Identity, shapes);
        Rect viewBox = ReadViewBox(root) ?? shapes.Aggregate(Rect.Empty, (bounds, shape) => Rect.Union(bounds, shape.Geometry.Bounds));
        return shapes.Count == 0 || viewBox.IsEmpty ? null : new SvgDocument(viewBox, shapes);
    }

    private readonly record struct Style(string Fill, string Stroke, double StrokeWidth);

    private static void AddShapes(XElement element, Style inherited, Matrix outer, List<SvgShape> shapes)
    {
        var style = new Style(
            ((string?)element.Attribute("fill"))?.Trim() ?? inherited.Fill,
            ((string?)element.Attribute("stroke"))?.Trim() ?? inherited.Stroke,
            ReadDouble(element, "stroke-width") ?? inherited.StrokeWidth);
        Matrix matrix = ReadTransform((string?)element.Attribute("transform"));
        matrix.Append(outer);

        Geometry? geometry = element.Name.LocalName switch
        {
            "path" => ReadPath(element),
            "circle" => ReadCircle(element),
            _ => null,
        };
        if (geometry is not null)
        {
            if (!matrix.IsIdentity)
            {
                geometry = geometry.Clone();
                geometry.Transform = new MatrixTransform(matrix);
            }
            geometry.Freeze();
            // SVG's own defaults: an unstated fill paints, an unstated stroke does not.
            bool filled = !IsNone(style.Fill);
            bool stroked = style.Stroke.Length > 0 && !IsNone(style.Stroke);
            double scale = Math.Sqrt(Math.Abs(matrix.Determinant));
            shapes.Add(new SvgShape(geometry, filled, ReadBrush(style.Fill), stroked, ReadBrush(style.Stroke), style.StrokeWidth * scale,
                string.Equals((string?)element.Attribute("class"), "accent", StringComparison.Ordinal)));
        }

        foreach (XElement child in element.Elements())
            AddShapes(child, style, matrix, shapes);
    }

    private static Geometry? ReadPath(XElement element)
    {
        string? data = (string?)element.Attribute("d");
        if (string.IsNullOrWhiteSpace(data))
            return null;
        // F1 = nonzero, SVG's default; WPF's own default is even-odd.
        bool evenOdd = string.Equals((string?)element.Attribute("fill-rule"), "evenodd", StringComparison.OrdinalIgnoreCase);
        return Geometry.Parse((evenOdd ? "F0 " : "F1 ") + data);
    }

    private static Geometry? ReadCircle(XElement element) =>
        ReadDouble(element, "r") is { } radius
            ? new EllipseGeometry(new Point(ReadDouble(element, "cx") ?? 0, ReadDouble(element, "cy") ?? 0), radius, radius)
            : null;

    private static bool IsNone(string value) => string.Equals(value, "none", StringComparison.OrdinalIgnoreCase);

    private static Brush? ReadBrush(string value)
    {
        if (value.Length == 0 || IsNone(value) || string.Equals(value, "currentColor", StringComparison.OrdinalIgnoreCase))
            return null;
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        brush.Freeze();
        return brush;
    }

    /// <summary>translate and scale, applied the way SVG does: the last one written is the first to act.</summary>
    private static Matrix ReadTransform(string? value)
    {
        Matrix matrix = Matrix.Identity;
        foreach (string part in (value ?? "").Split(')', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int open = part.IndexOf('(');
            if (open < 0)
                throw new FormatException("SVG transform: " + value);
            double[] numbers = Numbers(part[(open + 1)..]);
            switch (part[..open].Trim(' ', ','))
            {
                case "translate":
                    matrix.TranslatePrepend(numbers[0], numbers.Length > 1 ? numbers[1] : 0);
                    break;
                case "scale":
                    matrix.ScalePrepend(numbers[0], numbers.Length > 1 ? numbers[1] : numbers[0]);
                    break;
                default:
                    throw new FormatException("SVG transform: " + value);
            }
        }
        return matrix;
    }

    private static double[] Numbers(string value) => value
        .Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
        .Select(part => double.Parse(part, NumberStyles.Float, CultureInfo.InvariantCulture))
        .ToArray();

    private static Rect? ReadViewBox(XElement root) =>
        (string?)root.Attribute("viewBox") is { } raw && Numbers(raw) is { Length: 4 } box
            ? new Rect(box[0], box[1], box[2], box[3])
            : null;

    private static double? ReadDouble(XElement element, string attributeName) =>
        double.TryParse((string?)element.Attribute(attributeName), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            ? value
            : null;
}
