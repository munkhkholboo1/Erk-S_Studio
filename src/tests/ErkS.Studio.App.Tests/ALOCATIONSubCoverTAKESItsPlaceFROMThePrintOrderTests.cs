using ErkS.Studio;

namespace ErkS.Studio.App.Tests;

/// <summary>
/// 🔴 ART-07, 2026-12-04: the shared album kept the location sub-covers in the order the
/// server once gave them (Бэлх 300, Донгой 400, Чулуут 500) while this device prints
/// Донгой, Бэлх, Чулуут - and the server ranks the location blocks by those orders.
/// </summary>
public sealed class ALOCATIONSubCoverTAKESItsPlaceFROMThePrintOrderTests
{
    private static StudioCloudAlbumSection SubCover(string location, int order, int firstPage) => new()
    {
        Code = "generated:building-sub-cover:category:" + location,
        SectionKey = "category:" + location,
        ComponentKind = "Generated",
        Order = order,
        PageNumbers = [firstPage],
    };

    private static StudioCloudAlbumSection Other(string code, int order, int firstPage) => new()
    {
        Code = code,
        Order = order,
        PageNumbers = [firstPage],
    };

    [Fact]
    public void SubCoversSwapTheirOrdersToFollowThePrintOrder()
    {
        StudioCloudAlbumSection cover = Other("generated:cover:Cover", 0, 1);
        StudioCloudAlbumSection dongoi = SubCover("Донгой", 400, 6);
        StudioCloudAlbumSection dongoiPages = Other("source:x:dongoi|album-slice|a", 600, 7);
        StudioCloudAlbumSection belkh = SubCover("Бэлх", 300, 35);
        StudioCloudAlbumSection belkhPages = Other("source:x:belkh|album-slice|b", 1200, 36);
        StudioCloudAlbumSection chuluut = SubCover("Чулуутын гүүр", 500, 58);

        StudioUrbanLocationSubCoverOrderPolicy.Apply(
            [cover, dongoi, dongoiPages, belkh, belkhPages, chuluut]);

        Assert.Equal(300, dongoi.Order);
        Assert.Equal(400, belkh.Order);
        Assert.Equal(500, chuluut.Order);
        Assert.Equal(0, cover.Order);
        Assert.Equal(600, dongoiPages.Order);
        Assert.Equal(1200, belkhPages.Order);
    }

    [Fact]
    public void BuildingSubCoversAreLeftAlone()
    {
        StudioCloudAlbumSection second = new()
        {
            Code = "generated:building-sub-cover:studio-building:b2",
            SectionKey = "studio-building:b2",
            Order = 900,
            PageNumbers = [3],
        };
        StudioCloudAlbumSection first = new()
        {
            Code = "generated:building-sub-cover:studio-building:b1",
            SectionKey = "studio-building:b1",
            Order = 100,
            PageNumbers = [9],
        };

        StudioUrbanLocationSubCoverOrderPolicy.Apply([second, first]);

        Assert.Equal(900, second.Order);
        Assert.Equal(100, first.Order);
    }
}
