using System.Reflection;
using System.Windows;
using System.Windows.Media;

namespace ErkS.Studio.App.Tests;

/// <summary>The brand files Studio draws from: every named icon is shipped and readable, and the lockup keeps its shape.</summary>
public sealed class StudioBrandAssetTests
{
    public static TheoryData<string> IconNames()
    {
        var names = new TheoryData<string>();
        foreach (FieldInfo field in typeof(StudioIcons).GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.IsLiteral))
            names.Add((string)field.GetRawConstantValue()!);
        return names;
    }

    [Theory]
    [MemberData(nameof(IconNames))]
    public void EVERYNamedIconIsShippedAndDrawn(string name)
    {
        SvgDocument? icon = SvgIconLoader.TryRead(StudioIcons.AssetPath(name));

        Assert.NotNull(icon);
        Assert.Equal(new Rect(0, 0, 24, 24), icon.ViewBox);
        Assert.All(icon.Shapes, shape =>
        {
            Assert.True(shape.Stroked);
            Assert.False(shape.Filled);
            // The body follows the text colour; only the accent brings its own.
            Assert.Equal(shape.Accent, shape.Stroke is not null);
        });
    }

    [Fact]
    public void THELockupsGroupTransformIsApplied()
    {
        SvgDocument? lockup = SvgIconLoader.TryRead(StudioWidgets.GetAssetPath("st-lockup-dark.svg"));

        Assert.NotNull(lockup);
        Rect drawn = lockup.Shapes.Aggregate(Rect.Empty, (all, shape) => Rect.Union(all, shape.Geometry.Bounds));
        Assert.True(lockup.ViewBox.Contains(drawn), $"{drawn} leaves the view box {lockup.ViewBox}");
        Assert.True(drawn.Height > lockup.ViewBox.Height * 0.8);
    }

    [Fact]
    public void THEMarkAndTheIconFileAreShipped()
    {
        Assert.NotNull(SvgIconLoader.TryLoad(StudioWidgets.GetAssetPath("st-mark-dark.svg")));
        Assert.True(File.Exists(StudioWidgets.GetAssetPath("st.ico")));
        Assert.Null(SvgIconLoader.TryLoad(StudioWidgets.GetAssetPath("no-such-file.svg")));
    }

    [Fact]
    public void THEBrandColourIsTheInkAndNotTheOldIndigo()
    {
        Assert.Equal(Color.FromRgb(0x0B, 0x12, 0x20), StudioTheme.BrandColor);
    }

    /// <summary>An icon name left empty draws a blank gap before the words, and nothing else says so.</summary>
    [Fact]
    public void NOButtonIsLeftWithoutItsIconAndEveryNamedSvgIsShipped()
    {
        string root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src", "ErkS.Studio.App")))
            root = Path.GetDirectoryName(root)!;
        string app = Path.Combine(root, "src", "ErkS.Studio.App");
        foreach (string file in Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories)
                     .Where(file => !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)))
        {
            string source = File.ReadAllText(file);
            Assert.DoesNotMatch(@"CreateAction(Icon)?Button\(\s*""""\s*,", source);
            foreach (System.Text.RegularExpressions.Match named in System.Text.RegularExpressions.Regex.Matches(source, @"GetAssetPath\(""([\w-]+\.svg)""\)"))
                Assert.True(File.Exists(Path.Combine(app, "Assets", named.Groups[1].Value)), named.Value + " in " + file);
        }
    }
}
