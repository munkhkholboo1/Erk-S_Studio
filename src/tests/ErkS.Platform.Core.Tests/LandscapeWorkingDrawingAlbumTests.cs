using ErkS.Platform.Contracts;
using ErkS.Platform.Core.ProjectTypes;
using ErkS.Platform.Core.ProjectTypes.Building.WorkingDrawings;

namespace ErkS.Platform.Core.Tests;

/// <summary>
/// A landscape project at «Ажлын зураг» opens like working drawings - cover,
/// drawing list with the note, then ЕТ-1… - not with the concept album's
/// certificates, licences and planning task (owner, 2026-12-17, Dornod park).
/// </summary>
public sealed class LandscapeWorkingDrawingAlbumTests
{
    private static ProjectWorkspace Workspace(string stage)
    {
        var workspace = new ProjectWorkspace();
        workspace.Identity.ProjectType = LandscapeProjectType.TypeId;
        workspace.Identity.StageCode = stage;
        workspace.Deliverables.Albums.Add(new ProjectAlbumRecord { IsPrimary = true, Title = "Хуучин" });
        return workspace;
    }

    [Fact]
    public void Moving_to_the_working_stage_replaces_the_concept_pages_and_keeps_the_sheets()
    {
        ProjectWorkspace workspace = Workspace("working-drawings");
        var sheet = new AlbumPageDefinition { SheetKey = "source|sheet" };
        var album = new StudioAlbumDocument { Definition = BuildingArchitectureConceptAlbumTemplate.CreateDefinition("Хуучин") };
        album.Definition.Pages.Add(sheet);

        Assert.True(ProjectAlbumTemplateResolver.Apply(workspace, album));

        Assert.Equal(BuildingWorkingDrawingAlbumTemplate.TemplateId, album.Definition.TemplateId);
        Assert.Equal(["cover", "drawing-list-and-notes"],
            album.Definition.Composition.Where(item => item.Kind == AlbumCompositionKind.Generated).Select(item => item.Id));
        Assert.Same(sheet, Assert.Single(album.Definition.Pages));
        Assert.Equal(LandscapeProjectType.WorkingDrawingAlbumTitle, album.Definition.Title);
        Assert.Equal(LandscapeProjectType.WorkingDrawingAlbumTitle, workspace.PrimaryAlbum.Title);
        Assert.True(album.Definition.GeneralPlanIsTheSet);
        Assert.False(ProjectAlbumTemplateResolver.Apply(workspace, album));
    }

    [Fact]
    public void The_concept_stage_keeps_its_album()
    {
        ProjectWorkspace workspace = Workspace("concept");
        Assert.Equal(BuildingArchitectureConceptAlbumTemplate.TemplateId,
            ProjectAlbumTemplateResolver.CreateDefinition(workspace).TemplateId);
    }

    [Fact]
    public void One_album_whatever_building_groups_are_left_over()
    {
        ProjectWorkspace workspace = Workspace("working-drawings");
        workspace.BuildingGroups.Add(new ProjectBuildingGroup { Id = "a", Name = "Барилга 1", Order = 1 });
        BuildingWorkingDrawingAlbumCatalog.EnsureAlbums(workspace);
        ProjectAlbumRecord only = Assert.Single(workspace.Deliverables.Albums);
        Assert.True(only.IsPrimary);
        Assert.Equal(LandscapeProjectType.WorkingDrawingAlbumTitle, only.Title);
    }

    [Fact]
    public void Cover_names_landscape_drawings_and_the_building_review_stays_out()
    {
        Assert.Equal(LandscapeProjectType.WorkingDrawingCoverTitle,
            AlbumCoverStyle.Resolve(BuildingWorkingDrawingAlbumTemplate.TemplateId, drawsWorkingDrawingEtalon: true, landscape: true));
        Assert.Equal(AlbumCoverStyle.WorkingDrawing,
            AlbumCoverStyle.Resolve(BuildingWorkingDrawingAlbumTemplate.TemplateId, drawsWorkingDrawingEtalon: true));
        Assert.False(AlbumReviewChecklist.AppliesTo(LandscapeProjectType.TypeId, "working-drawings"));
        Assert.True(AlbumReviewChecklist.AppliesTo(BuildingDesignProjectType.TypeId, "working-drawings"));
    }

    [Fact]
    public void A_marked_sheet_stands_in_the_general_plan_part()
    {
        AlbumDefinition definition = BuildingWorkingDrawingAlbumTemplate.CreateFor(LandscapeProjectType.TypeId);
        var entry = new SheetPackageEntry { Discipline = "ЕТ", Name = "Өндөржилт төлөвлөлт, хуудас 01" };
        Guid? section = BuildingWorkingDrawingAlbumTemplate.ResolveSectionId(
            definition, entry, BuildingWorkingDrawingAlbumTemplate.FindSourceSlot(definition));
        Assert.Equal(BuildingWorkingDrawingAlbumTemplate.GeneralPlanSectionTitle,
            definition.Sections.Single(item => item.Id == section).Title);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(43)]
    [InlineData(90)]
    public void The_drawing_list_gets_the_pages_its_rows_need_on_plain_a3(int sheets)
    {
        AlbumDefinition definition = BuildingWorkingDrawingAlbumTemplate.CreateFor(LandscapeProjectType.TypeId);
        for (int i = 0; i < sheets; i++)
            definition.Pages.Add(new AlbumPageDefinition { SheetKey = "s|" + i });
        IReadOnlyList<ConceptGeneratedPagePlan> plans =
            BuildingArchitectureConceptGeneratedPagePlanner.Create(new AlbumProject { Album = definition });
        int listPages = plans.Count - 1, perPage = DrawingListPagination.RowsPerPage(
            WorkingDrawingPageLayout.Resolve(DrawingListPagination.ListFormat(definition)));
        Assert.InRange(sheets + plans.Count, 1, listPages * perPage);
        Assert.True(listPages == 1 || sheets + plans.Count - 1 > (listPages - 1) * perPage);
        Assert.Equal(Enumerable.Range(1, plans.Count).Select(n => n.ToString()), plans.Select(plan => plan.Number));
    }
}
