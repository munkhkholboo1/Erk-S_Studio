using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using ErkS.Studio;

namespace ErkS.Studio.App.Tests;

/// <summary>
/// Studio's icons, read by its own SVG loader.
///
/// 🔴 THE LOADER READ ONLY FILL. The Erk-S icon set is drawn with strokes:
/// fill="none" and stroke="currentColor" on the root. A loader that reads fill
/// alone turns "none" into a transparent brush and draws such an icon as
/// nothing - the pan, distance, radius and chat icons already came out blank.
///
/// The icon set replaces three kinds of icon at once (filled SVGs, stroked SVGs
/// and Windows font glyphs), so every icon the source names has to ship, and
/// every shipped icon has to be the one system.
/// </summary>
public sealed class AnICONDrawnWithSTROKESIsNotBLANKTests
{
    private const string StrokeOnly =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" " +
        "stroke-width=\"1.75\" stroke-linecap=\"round\" stroke-linejoin=\"round\">" +
        "<path d=\"M5 19 19 5\"/><path d=\"M4 12h16\" stroke=\"#A9D1FF\"/></svg>";

    private const string FilledOnly =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"><path d=\"M4 4h16v16H4z\"/></svg>";

    [Fact]
    public void ASTROKEOnlyIconLeavesInk()
    {
        Assert.True(InkedPixels(StrokeOnly) > 40, "a stroke-only icon rendered blank");
    }

    [Fact]
    public void AFILLEDIconStillLeavesInk()
    {
        Assert.True(InkedPixels(FilledOnly) > 200, "a filled icon stopped rendering");
    }

    [Fact]
    public void EVERYIconTheSourceNamesShips()
    {
        var app = Path.Combine(FindSourceRoot().FullName, "ErkS.Studio.App");
        var named = Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), "\"(icon-[a-z0-9-]+\\.svg)\"").Select(m => m.Groups[1].Value))
            .Concat(StudioIconMap.AllGlyphAssets)
            .Distinct()
            .ToList();

        Assert.NotEmpty(named);
        var missing = named.Where(name => !File.Exists(Path.Combine(app, "Assets", name))).ToList();
        Assert.True(missing.Count == 0, "missing icon files: " + string.Join(", ", missing));
    }

    [Fact]
    public void EVERYShippedIconIsTheErkSIconSystem()
    {
        var assets = Path.Combine(FindSourceRoot().FullName, "ErkS.Studio.App", "Assets");
        var strays = Directory.EnumerateFiles(assets, "icon-*.svg")
            .Where(file =>
            {
                var root = XDocument.Load(file).Root!;
                return (string?)root.Attribute("viewBox") != "0 0 24 24"
                    || (string?)root.Attribute("fill") != "none"
                    || (string?)root.Attribute("stroke") != "currentColor"
                    || (string?)root.Attribute("stroke-width") != "1.75";
            })
            .Select(Path.GetFileName)
            .ToList();

        Assert.True(strays.Count == 0, "icons outside the 24 px stroke system: " + string.Join(", ", strays));
    }

    private static int InkedPixels(string svg)
    {
        var path = Path.Combine(Path.GetTempPath(), $"erks-icon-{Guid.NewGuid():N}.svg");
        File.WriteAllText(path, svg);
        try
        {
            return OnStaThread(() =>
            {
                var source = Assert.IsAssignableFrom<BitmapSource>(SvgIconLoader.TryLoad(path));
                int stride = source.PixelWidth * 4;
                var pixels = new byte[stride * source.PixelHeight];
                source.CopyPixels(pixels, stride, 0);
                int inked = 0;
                for (int i = 3; i < pixels.Length; i += 4)
                {
                    if (pixels[i] > 0)
                        inked++;
                }

                return inked;
            });
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static T OnStaThread<T>(Func<T> work)
    {
        T result = default!;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = work();
            }
            catch (Exception error)
            {
                failure = error;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            throw new InvalidOperationException("Rendering the icon failed.", failure);
        return result;
    }

    private static DirectoryInfo FindSourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "src", "src");
            if (Directory.Exists(candidate))
                return new DirectoryInfo(candidate);
            directory = directory.Parent;
        }

        Assert.Fail("the source tree was not found; this test reads it");
        return new DirectoryInfo(".");
    }
}
