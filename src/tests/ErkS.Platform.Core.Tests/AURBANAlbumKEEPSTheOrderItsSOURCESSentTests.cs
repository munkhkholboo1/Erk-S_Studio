using ErkS.Platform.Contracts;
using ErkS.Platform.Core;
using ErkS.Platform.Core.ProjectTypes.UrbanPlanning;

namespace ErkS.Platform.Core.Tests;

/// <summary>
/// ART-07, 2026-12-03 (Мань эр: «Студио руу хуудаснууд очихдоо EC дээрх
/// дараалалаа алдаад байна … дэд нүүр хуудаснууд нь байраа алдчихсан»).
/// EC sent Чулуутын гүүр in its own order - plans, zoning, phases, roads, then
/// «Ногоон байгууламж», «Хог хаягдлын менежмент». Every time the album was
/// shown, the concept album's ranking by page type moved the two pages that
/// match an urban slot in front of the location, and its sub-cover with them.
/// </summary>
public sealed class AURBANAlbumKEEPSTheOrderItsSOURCESSentTests
{
    [Fact]
    public void THEPagesAREShownInTheOrderTheySTAND()
    {
        AlbumDefinition album = UrbanPlanningAlbumTemplate.CreateDefinition(
            PartialMasterPlanDrawingSequence.StageType);
        Assert.True(BuildingArchitectureConceptAlbumSequencer.KeepsStoredOrder(album));
        string[] kinds =
        [
            "Архитектур орон зайн төлөвлөлт",
            "Архитектур орон зайн бүсчлэл",
            "Зам тээврийн сүлжээ",
            "Ногоон байгууламж",
            "Хог хаягдлын менежмент",
            "Гамшгийн менежмент",
        ];
        List<AlbumPageDefinition> stored = kinds
            .Select((kind, index) => new AlbumPageDefinition
            {
                SheetKey = $"ec-source|sheet-{index}",
                ContentKindOverride = kind,
            })
            .ToList();
        album.Pages.AddRange(stored);

        IReadOnlyList<AlbumPageDefinition> shown =
            BuildingArchitectureConceptAlbumSequencer.OrderPages(
                album,
                album.Pages,
                new SheetLibrary(),
                []);
        IReadOnlyList<AlbumPageDefinition> afterPackage =
            BuildingArchitectureConceptAlbumSequencer.OrderPagesAfterSourceReconciliation(
                album,
                album.Pages,
                new SheetLibrary(),
                [],
                "ec-source");

        Assert.Equal(stored.Select(page => page.Id), shown.Select(page => page.Id));
        Assert.Equal(stored.Select(page => page.Id), afterPackage.Select(page => page.Id));
    }
}
