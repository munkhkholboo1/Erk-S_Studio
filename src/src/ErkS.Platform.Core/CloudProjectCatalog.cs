namespace ErkS.Platform.Core;

public sealed class ProjectCatalogItem
{
    public required string ProjectPath { get; init; }
    public required string ProjectId { get; init; }
    public required string ProjectCode { get; init; }
    public required string DisplayName { get; init; }
    public required string StageName { get; init; }
    public required string DesignOrganization { get; init; }
    public required string CreationChannel { get; init; }
    public required string InitiatorType { get; init; }
    public required string InitiatorOrganization { get; init; }
    public required string Origin { get; init; }
    public required string SyncStatus { get; init; }
    public required DateTime LastWriteTimeUtc { get; init; }
    public bool IsLegacyProject { get; init; }

    /// <summary>
    /// How many design sources the folder holds. Carried so two folders claiming
    /// the same project can be ranked by which one holds the work - see
    /// ProjectFolderPlanner.Rank.
    /// </summary>
    public int LocalSourceCount { get; init; }

    /// <summary>Changes made here that this account can send and the cloud has not accepted yet.</summary>
    public int PendingChangeCount { get; init; }

    /// <summary>Waiting changes only another member may send; never this computer's debt.</summary>
    public int PendingElsewhereCount { get; init; }

    /// <summary>The cloud's token when this copy was last level with it (ProjectCloudLink.LastLevelCloudToken).</summary>
    public string LevelCloudToken { get; init; } = "";

    /// <summary>The accounts whose sources the cloud project holds, as this copy last saw them.</summary>
    public IReadOnlyList<string> SharedSourceOwners { get; init; } = [];
}

/// <param name="Mine">Waiting work the asking account can send.</param>
/// <param name="Others">Waiting work it may not.</param>
public readonly record struct ProjectPendingChanges(int Mine, int Others);

public interface IProjectCatalog
{
    IReadOnlyList<ProjectCatalogItem> ListProjects();
}

/// <summary>
/// Unified local catalog. Cloud/local are status attributes of a project, not
/// separate project collections in the Studio UI.
/// </summary>
public sealed class LocalProjectCatalog : IProjectCatalog
{
    public static string DefaultRoot => ProjectWorkspacePaths.DefaultRoot;

    private readonly string rootDirectory;

    public LocalProjectCatalog()
        : this(DefaultRoot)
    {
    }

    public LocalProjectCatalog(string rootDirectory)
    {
        this.rootDirectory = rootDirectory;
    }

    /// <summary>
    /// Every project folder on this disk, ONE ROW PER FOLDER.
    ///
    /// Deliberately not ListProjects: that groups by project id and keeps only
    /// the most recently written folder, which is exactly what hid a project's
    /// real home behind an empty twin. A planner deciding where a project lives
    /// has to see both.
    /// </summary>
    public IReadOnlyList<LocalProjectFolder> ListProjectFolders()
    {
        if (!Directory.Exists(rootDirectory))
            return [];

        var folders = new List<LocalProjectFolder>();
        foreach (string path in Directory.EnumerateFiles(
                     rootDirectory,
                     "*" + ProjectWorkspace.FileExtension,
                     SearchOption.AllDirectories)
                 .Where(path => !IsBackupMirrorPath(path)))
        {
            try
            {
                ProjectWorkspace project = ProjectWorkspaceStore.Load(path);
                folders.Add(new LocalProjectFolder(
                    Path.GetFullPath(path),
                    string.IsNullOrWhiteSpace(project.Cloud.ServerProjectId)
                        ? project.ProjectId
                        : project.Cloud.ServerProjectId,
                    project.Sources.Count,
                    File.GetLastWriteTimeUtc(path)));
            }
            catch
            {
                // One unreadable project must not hide the rest.
            }
        }

        return folders;
    }

    public IReadOnlyList<ProjectCatalogItem> ListProjects() => ListProjects(null);

    /// <param name="pendingChanges">Who can send what is waiting; null counts all of it as this account's.</param>
    public IReadOnlyList<ProjectCatalogItem> ListProjects(Func<ProjectWorkspace, ProjectPendingChanges>? pendingChanges)
    {
        if (!Directory.Exists(rootDirectory))
        {
            return [];
        }

        var projects = new List<ProjectCatalogItem>();
        var workspaceFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(
                     rootDirectory,
                     "*" + ProjectWorkspace.FileExtension,
                     SearchOption.AllDirectories)
                 .Where(path => !IsBackupMirrorPath(path)))
        {
            try
            {
                var project = ProjectWorkspaceStore.Load(path);
                workspaceFolders.Add(ProjectWorkspacePaths.GetProjectFolder(path));
                bool cloud = project.Cloud.Origin.Equals(ProjectOrigins.Cloud, StringComparison.OrdinalIgnoreCase);
                projects.Add(FromWorkspace(
                    path,
                    project,
                    !cloud ? default : pendingChanges?.Invoke(project) ?? new ProjectPendingChanges(StudioPendingWork.Of(project).Total, 0)));
            }
            catch
            {
                // One invalid project must not hide the rest of the catalog.
            }
        }

        foreach (var path in Directory.EnumerateFiles(
                     rootDirectory,
                     "*" + AlbumProject.FileExtension,
                     SearchOption.AllDirectories)
                 .Where(path => !IsBackupMirrorPath(path)))
        {
            try
            {
                var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
                if (IsBelowWorkspace(folder, workspaceFolders) || IsAlbumDocument(path))
                {
                    continue;
                }

                var legacy = AlbumProjectStore.Load(path);
                projects.Add(FromLegacy(path, legacy));
            }
            catch
            {
            }
        }

        return projects
            .GroupBy(
                item => string.IsNullOrWhiteSpace(item.ProjectId)
                    ? $"{item.ProjectCode}|{Path.GetDirectoryName(item.ProjectPath)}"
                    : item.ProjectId,
                StringComparer.OrdinalIgnoreCase)
            .Select(Preferred)
            .OrderByDescending(project => project.LastWriteTimeUtc)
            .ThenBy(project => project.ProjectCode, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Which of several folders claiming one project the catalogue shows.
    ///
    /// The rule is ProjectFolderPlanner's, not a second copy of it: the list and
    /// the open flow disagreeing about which folder is the project is precisely
    /// how a folder holding every source vanished from the catalogue behind an
    /// empty twin that a cloud refresh had just touched.
    /// </summary>
    private static ProjectCatalogItem Preferred(IEnumerable<ProjectCatalogItem> group)
    {
        List<ProjectCatalogItem> items = [.. group];
        if (items.Count == 1)
            return items[0];

        // A real workspace still outranks a legacy album document, as before.
        List<ProjectCatalogItem> pool = [.. items.Where(item => !item.IsLegacyProject)];
        if (pool.Count == 0)
            pool = items;

        IReadOnlyList<LocalProjectFolder> ranked = ProjectFolderPlanner.Rank(
            pool.Select(item => new LocalProjectFolder(
                item.ProjectPath,
                item.ProjectId,
                item.LocalSourceCount,
                item.LastWriteTimeUtc)));
        return pool.First(item => string.Equals(
            item.ProjectPath,
            ranked[0].ProjectPath,
            StringComparison.OrdinalIgnoreCase));
    }

    private static ProjectCatalogItem FromWorkspace(string path, ProjectWorkspace project, ProjectPendingChanges pending) => new()
    {
        ProjectPath = path,
        ProjectId = string.IsNullOrWhiteSpace(project.Cloud.ServerProjectId)
            ? project.ProjectId
            : project.Cloud.ServerProjectId,
        ProjectCode = string.IsNullOrWhiteSpace(project.Cloud.CloudProjectCode)
            ? project.Code
            : project.Cloud.CloudProjectCode,
        DisplayName = project.Name,
        StageName = project.Identity.StageName,
        DesignOrganization = project.DesignOrganizationDisplayName,
        CreationChannel = project.Creation.Channel,
        InitiatorType = project.Creation.InitiatorType,
        InitiatorOrganization = project.Creation.InitiatorOrganizationName,
        Origin = project.Cloud.Origin,
        SyncStatus = project.Cloud.SyncStatus,
        LastWriteTimeUtc = File.GetLastWriteTimeUtc(path),
        IsLegacyProject = false,
        LocalSourceCount = project.Sources.Count,
        PendingChangeCount = pending.Mine,
        PendingElsewhereCount = pending.Others,
        LevelCloudToken = project.Cloud.LastLevelCloudToken ?? "",
        SharedSourceOwners = project.Cloud.SharedSources
            .Select(source => source.OwnerEmail.Length > 0 ? source.OwnerEmail : source.RegisteredBy)
            .Where(owner => owner.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList(),
    };

    private static ProjectCatalogItem FromLegacy(string path, AlbumProject project) => new()
    {
        ProjectPath = path,
        ProjectId = project.ServerProjectId,
        ProjectCode = string.IsNullOrWhiteSpace(project.CloudProjectCode) ? project.Code : project.CloudProjectCode,
        DisplayName = project.Name,
        StageName = "Загвар зураг",
        DesignOrganization = string.IsNullOrWhiteSpace(project.DesignOrganizationName)
            ? project.Company.Name
            : project.DesignOrganizationName,
        CreationChannel = string.IsNullOrWhiteSpace(project.ServerProjectId)
            ? ProjectCreationChannels.Imported
            : ProjectCreationChannels.Server,
        InitiatorType = !string.IsNullOrWhiteSpace(project.PlanningAuthorityName)
            ? ProjectInitiatorTypes.GovernmentAuthority
            : ProjectInitiatorTypes.DesignOrganization,
        InitiatorOrganization = !string.IsNullOrWhiteSpace(project.PlanningAuthorityName)
            ? project.PlanningAuthorityName
            : string.IsNullOrWhiteSpace(project.DesignOrganizationName)
                ? project.Company.Name
                : project.DesignOrganizationName,
        Origin = string.IsNullOrWhiteSpace(project.ServerProjectId) ? ProjectOrigins.Local : ProjectOrigins.Cloud,
        SyncStatus = string.IsNullOrWhiteSpace(project.CloudStatus)
            ? (string.IsNullOrWhiteSpace(project.ServerProjectId) ? ProjectSyncStatuses.Local : ProjectSyncStatuses.Linked)
            : project.CloudStatus,
        LastWriteTimeUtc = File.GetLastWriteTimeUtc(path),
        IsLegacyProject = true,
    };

    private static bool IsBelowWorkspace(string folder, HashSet<string> workspaceFolders)
    {
        return workspaceFolders.Any(root => ProjectWorkspacePaths.IsInside(root, folder));
    }

    private static bool IsAlbumDocument(string path)
    {
        return StudioAlbumDocumentStore.IsAlbumDocument(path);
    }

    private bool IsBackupMirrorPath(string path)
    {
        string relativePath = Path.GetRelativePath(rootDirectory, path);
        string? folder = Path.GetDirectoryName(relativePath);
        if (string.IsNullOrWhiteSpace(folder))
            return false;

        return folder
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(segment => segment.EndsWith(".old", StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Future server boundary after Studio account sign-in.</summary>
public sealed class ServerProjectCatalogPlaceholder : IProjectCatalog
{
    public IReadOnlyList<ProjectCatalogItem> ListProjects() => [];
}
