// The shared merge (ErkS.AlbumMerge) is compiled in only when the server
// repository sits beside this one; a checkout of this repository alone (CI)
// has none, so this test is built only where the merge is.
#if ERKS_ALBUM_MERGE
using ErkS.AlbumMerge;
using ErkS.Platform.Core;

namespace ErkS.Studio.App.Tests;

/// <summary>
/// Owner, 2026-12-17 (Dornod): «хуудаснуудын дараалал алдаатай орсон байна». The album on this
/// computer ran ЕТ-1…, then БА-1…; the Cloud's had them shuffled by bare sheet number.
/// </summary>
public sealed class MarksKeepTheirOrderInTheCloudTests
{
    private static List<AlbumBuildComponentPage> Pages(params string[] numbers) =>
        numbers.Select((number, index) => new AlbumBuildComponentPage
        {
            PageNumber = 12 + index,
            PageKey = "page-" + (numbers.Length - index),
            SortKey = $"{number}|id{(index * 7) % 5}|00000001",
            SequenceKey = "working-drawing-sheets",
        }).ToList();

    private static int[] CloudOrder(IReadOnlyList<AlbumBuildComponentPage> pages) =>
        AlbumPageOrder.Resolve(
                pages.Select(page => new AlbumMergePage
                {
                    PageNumber = page.PageNumber,
                    PageKey = page.PageKey,
                    SortKey = page.SortKey,
                    SequenceKey = page.SequenceKey,
                }),
                pages.Select(page => page.PageNumber).ToArray(),
                "",
                "working-drawing-sheets",
                "source:x")
            .Select(page => page.PageNumber)
            .ToArray();

    [Fact]
    public void TwoMarksOfOneSourceComeBackInThePrintedOrder()
    {
        List<AlbumBuildComponentPage> pages = Pages("1", "2", "10", "43", "1", "2", "3", "249");
        Dictionary<int, string> marks = pages.ToDictionary(page => page.PageNumber, page => page.PageNumber < 16 ? "ЕТ" : "БА");
        int[] printed = pages.Select(page => page.PageNumber).ToArray();
        Assert.NotEqual(printed, CloudOrder(pages));

        WorkingDrawingSheetNumbering.KeepPrintedOrder(pages, marks);

        Assert.Equal(printed, CloudOrder(pages));
    }

    [Fact]
    public void OneMarkKeepsItsKeysAsTheyWere()
    {
        List<AlbumBuildComponentPage> pages = Pages("1", "2", "10");
        string[] before = pages.Select(page => page.SortKey).ToArray();

        WorkingDrawingSheetNumbering.KeepPrintedOrder(pages, pages.ToDictionary(page => page.PageNumber, _ => "БА"));

        Assert.Equal(before, pages.Select(page => page.SortKey));
        Assert.Equal(pages.Select(page => page.PageNumber), CloudOrder(pages));
    }
}
#endif
