namespace ErkS.Platform.Core;

/// <summary>
/// The site-context maps a design source draws itself (Erk-S CAD: its own base map, the planning boundary, its roads and
/// buildings) -- <c>erks-cad.site-location.png</c> and <c>erks-cad.site-overview.png</c> beside the source's site manifest.
/// They are the «Байршлын схем» and «Орчны тойм» pictures as they come, so the album's site page follows the source
/// without anybody opening the map editor (owner 2026-12-18: «байршлын схемийг EC талтай холбогдож үүсдэг болго»).
/// A map the person saved in Studio's own editor is theirs and is never replaced; one that came from a source is
/// replaced whenever the source sends a new one.
/// </summary>
public static class ProjectSiteSourceSnapshots
{
    public const string LocationFileName = "erks-cad.site-location.png";
    public const string OverviewFileName = "erks-cad.site-overview.png";
    public const string SourceAttribution = "Erk-S CAD";

    public static bool Apply(ProjectWorkspace project, string? projectPath, IEnumerable<ProjectDesignSource> sources)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (string.IsNullOrWhiteSpace(projectPath) || project.SiteContext is null)
            return false;
        string? folder = null;
        foreach (ProjectDesignSource source in sources ?? [])
        {
            if (source is null || !CityGenProjectSiteManifestContract.IsSiteSourceKind(source.Kind))
                continue;
            string sidecar;
            try { sidecar = CityGenProjectSiteManifestContract.ResolveSidecarPath(source); }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { continue; }
            string? dir = string.IsNullOrWhiteSpace(sidecar) ? null : Path.GetDirectoryName(sidecar);
            if (dir is null || !File.Exists(Path.Combine(dir, LocationFileName)))
                continue;
            if (!string.IsNullOrWhiteSpace(project.SiteContext.Boundary.SourceId) &&
                !source.Id.Equals(project.SiteContext.Boundary.SourceId, StringComparison.OrdinalIgnoreCase))
                continue;   // the boundary's own source draws the maps
            folder = dir;
            break;
        }
        if (folder is null)
            return false;
        bool a = Take(projectPath, project.SiteContext.LocationScheme, Path.Combine(folder, LocationFileName), "assets/site-context/location-scheme.png");
        bool b = Take(projectPath, project.SiteContext.SurroundingsOverview, Path.Combine(folder, OverviewFileName), "assets/site-context/surroundings-overview.png");
        if (a || b)
            project.SiteContext.UpdatedAtUtc = DateTimeOffset.UtcNow;
        return a || b;
    }

    private static bool Take(string projectPath, ProjectMapViewport viewport, string file, string relative)
    {
        if (!File.Exists(file))
            return false;
        bool personOwned = viewport.HasSnapshot &&
                           !string.Equals(viewport.Attribution, SourceAttribution, StringComparison.Ordinal);
        if (personOwned)
            return false;
        string sha = ProjectDocumentFileStore.ComputeSha256(file);
        if (string.Equals(sha, viewport.SnapshotSha256, StringComparison.OrdinalIgnoreCase) && viewport.HasSnapshot)
            return false;
        string target = ProjectWorkspacePaths.ResolveInsideProject(projectPath, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target, overwrite: true);
        (int w, int h) = PngSize(target);
        viewport.SnapshotRelativePath = ProjectWorkspacePaths.ToRelativePath(projectPath, target);
        viewport.SnapshotSha256 = sha;
        viewport.SnapshotPixelWidth = w;
        viewport.SnapshotPixelHeight = h;
        viewport.Attribution = SourceAttribution;
        viewport.UpdatedAtUtc = DateTimeOffset.UtcNow;
        return true;
    }

    private static (int W, int H) PngSize(string path)
    {
        byte[] header = new byte[24];
        using FileStream stream = File.OpenRead(path);
        if (stream.Read(header, 0, 24) != 24)
            return (0, 0);
        int W = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
        int H = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
        return (W, H);
    }
}
