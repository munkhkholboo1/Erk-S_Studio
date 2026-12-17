namespace ErkS.Platform.Core.ProjectTypes;

public sealed class LandscapeProjectType : IStudioProjectTypeDefinition
{
    public const string TypeId = "landscape";

    /// <summary>The working-drawing album's title, and the line under the project's name on its cover.</summary>
    public const string WorkingDrawingAlbumTitle = "Тохижилтын ажлын зургийн альбум";
    public const string WorkingDrawingCoverTitle = "ТОХИЖИЛТЫН АЖЛЫН ЗУРАГ";
    public string Id => TypeId;
    public string Label => "Гадна тохижилт, ландшафт";
    public IReadOnlyList<StudioProjectStageDefinition> Stages { get; } =
    [
        new("concept", "Үзэл баримтлал, загвар шийдэл"),
        new("technical-design", "Техникийн зураг"),
        new("working-drawings", "Ажлын зураг"),
    ];
}
