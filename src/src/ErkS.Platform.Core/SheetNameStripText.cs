using System.Globalization;
using System.Text.RegularExpressions;

namespace ErkS.Platform.Core;

/// <summary>
/// The text of a sheet's 9 mm name strip, for every source (EC, PFA, PFR, Studio).
/// </summary>
/// <remarks>
/// Owner rule, 2026-12-03 (via EC): «Хуудасны нэрний бүх үсэг томоор бичигдэнэ. үсгийн өндөр
/// 4мм байна. хуудасны масштаб ташуу хаалтанд / Масштаб 1:5000 / гэж бичигдэнэ. Зурагтай бүх
/// хуудас шүү.» A sheet without a drawing scale (a list, a note) shows its name alone - a scale
/// is never invented for it.
/// </remarks>
public static partial class SheetNameStripText
{
    /// <summary>Printed cap height of the name, in millimetres.</summary>
    public const double TextHeightMm = 4.0;

    private static readonly CultureInfo Mongolian = CultureInfo.GetCultureInfo("mn-MN");

    public static string Compose(string? sheetName, string? scaleText)
    {
        string name = (sheetName ?? "").Trim().ToUpper(Mongolian);
        string? scale = Ratio(scaleText);
        if (scale is null)
            return name;
        return name.Length == 0
            ? $"/ Масштаб {scale} /"
            : $"{name}  / Масштаб {scale} /";
    }

    /// <summary>"1:5000" from "1:5000", "M 1:5000", "М1 : 500"; null when there is no ratio.</summary>
    public static string? Ratio(string? scaleText)
    {
        Match match = RatioPattern().Match(scaleText ?? "");
        return match.Success
            ? $"{match.Groups[1].Value}:{match.Groups[2].Value}"
            : null;
    }

    [GeneratedRegex(@"(\d+)\s*:\s*(\d+)")]
    private static partial Regex RatioPattern();
}
