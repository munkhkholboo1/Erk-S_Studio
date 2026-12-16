using ErkS.Platform.Core.ProjectTypes;

namespace ErkS.Platform.Core.Tests;

/// <summary>
/// Дорнод, 2026-12-16: a landscape project's EC set came out with «Ногоон
/// байгууламж» and «Зам тээврийн сүлжээ, огтлол» in front of the overview -
/// its sheet names match the slots of a building's concept album.
/// </summary>
public sealed class ALANDSCAPEAlbumKEEPSTheOrderECSentTests
{
    private static readonly string[] Names =
    [
        "Ерөнхий төлөвлөгөө (тойм)",
        "Ерөнхий төлөвлөгөө, хуудас 01",
        "Ерөнхий төлөвлөгөө, хуудас 02",
        "Зам тээврийн сүлжээ, огтлол",
        "Ногоон байгууламж",
        "Өндөржилт, хуудас 01",
    ];

    private static readonly string[] Slots =
        ["master-plan", "master-plan", "master-plan", "sections", "landscaping", ""];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ONLYALandscapeSetStandsAsItWASSent(bool landscape)
    {
        AlbumDefinition album = BuildingArchitectureConceptAlbumTemplate.CreateDefinition("test");
        album.GeneralPlanIsTheSet = landscape;
        var source = new ProjectDesignSource { Id = "ec", Kind = DesignSourceKind.ErkSCad };
        ProjectDesignSourceClassification.SetExplicitPurpose(
            source, ProjectDesignSourcePurpose.GeneralPlan);
        AlbumPageDefinition[] pages = Names
            .Select((name, index) => new AlbumPageDefinition
            {
                SheetKey = $"ec|{index}",
                TemplateSlotId = Slots[index],
                ContentKindOverride = name,
            })
            .ToArray();

        IReadOnlyList<ConceptAlbumSourcePage> shown =
            BuildingArchitectureConceptAlbumSequencer.Create(album, pages, new SheetLibrary(), [source]);
        string[] order = shown.Select(page => page.Page.SheetKey).ToArray();

        if (!landscape)
        {
            // A building's concept still opens with the authority's slots.
            Assert.Equal("ec|4", order[0]);
            return;
        }

        Assert.Equal(pages.Select(page => page.SheetKey), order);
        // 00-03 are Studio's own pages; the set goes straight on.
        Assert.Equal(["04", "05", "06", "07", "08", "09"], shown.Select(page => page.Number));
        Assert.Equal(10, BuildingArchitectureConceptAlbumSequencer.NextAutomaticNumber(album, shown, 4));
    }

    [Fact]
    public void THEProjectsTYPEDecidesIt()
    {
        var workspace = new ProjectWorkspace();
        workspace.Identity.ProjectType = LandscapeProjectType.TypeId;
        workspace.Identity.StageCode = "concept";
        workspace.Deliverables.Albums.Add(new ProjectAlbumRecord { IsPrimary = true });
        var document = new StudioAlbumDocument
        {
            Definition = BuildingArchitectureConceptAlbumTemplate.CreateDefinition("test"),
        };

        Assert.True(ProjectAlbumTemplateResolver.Apply(workspace, document));
        Assert.True(document.Definition.GeneralPlanIsTheSet);
        Assert.False(ProjectAlbumTemplateResolver.Apply(workspace, document));
        Assert.True(ProjectAlbumTemplateResolver.CreateDefinition(workspace).GeneralPlanIsTheSet);

        workspace.Identity.ProjectType = "building";
        Assert.True(ProjectAlbumTemplateResolver.Apply(workspace, document));
        Assert.False(document.Definition.GeneralPlanIsTheSet);
    }
}
