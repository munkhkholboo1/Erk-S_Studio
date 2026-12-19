using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ErkS.Studio;

/// <summary>One announcement picture the owner published for everybody's home page. What an id names never changes.</summary>
internal sealed class StudioPoster
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string ImageUrl { get; set; } = "";
    public string ThumbnailUrl { get; set; } = "";
    public string LinkUrl { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public DateTimeOffset PublishedAtUtc { get; set; }
}

/// <summary>The same list, with whether this account may change it. The server decides; Studio never guesses.</summary>
internal sealed class StudioPosterRights
{
    public bool CanPublish { get; set; }
    public List<StudioPoster> Posters { get; set; } = [];
}

internal sealed class StudioPosterPublished
{
    public StudioPoster Poster { get; set; } = new();
}

internal static class StudioPosterFile
{
    public const long MaximumBytes = 90L * 1024L * 1024L;
    private const int ThumbnailWidth = 1000;

    public static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        _ => "",
    };

    /// <summary>Why the file cannot be published; empty when it can.</summary>
    public static string Refusal(string path)
    {
        if (!File.Exists(path))
            return "Зургийн файл олдсонгүй.";
        if (ContentType(path).Length == 0)
            return "Постер JPG, PNG эсвэл WebP зураг байна.";
        return new FileInfo(path).Length > MaximumBytes ? "Зураг 90 МБ-аас ихгүй байна." : "";
    }

    /// <summary>
    /// The card's small JPEG. Null when Windows cannot read the picture (WebP without its codec, or not a
    /// picture at all): such a file is not published.
    /// </summary>
    public static byte[]? Thumbnail(string path)
    {
        try
        {
            using FileStream file = File.OpenRead(path);
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            picture.DecodePixelWidth = ThumbnailWidth;
            picture.StreamSource = file;
            picture.EndInit();
            picture.Freeze();
            // A JPEG has no transparency: what was clear becomes the home page's own colour, not black.
            var flat = new DrawingVisual();
            var area = new System.Windows.Rect(0, 0, picture.PixelWidth, picture.PixelHeight);
            using (DrawingContext drawing = flat.RenderOpen())
            {
                drawing.DrawRectangle(StudioTheme.BrandBrush, null, area);
                drawing.DrawImage(picture, area);
            }
            var pixels = new RenderTargetBitmap(picture.PixelWidth, picture.PixelHeight, 96, 96, PixelFormats.Pbgra32);
            pixels.Render(flat);
            var encoder = new JpegBitmapEncoder { QualityLevel = 90, Frames = { BitmapFrame.Create(pixels) } };
            using var output = new MemoryStream();
            encoder.Save(output);
            return output.ToArray();
        }
        catch (Exception exception) when (exception is NotSupportedException or IOException or ArgumentException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
