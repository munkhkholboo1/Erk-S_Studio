using ErkS.Platform.Core;

namespace ErkS.Studio;

/// <summary>
/// What a project's card may call «илгээгдээгүй»: the waiting work THIS account can send from this computer.
/// The open project's indicator makes the same split (ShellView.PendingSplit, StudioPendingWork.BlockedByPermission);
/// counting every waiting piece put «17 өөрчлөлт илгээгдээгүй» on projects where the rest belongs to somebody else.
/// Unlike the indicator it does not read the files themselves: the list covers every project at once.
/// </summary>
internal static class StudioCardPendingWork
{
    public static ProjectPendingChanges Split(ProjectWorkspace project, string? accountEmail, string deviceFingerprint)
    {
        ArgumentNullException.ThrowIfNull(project);
        string email = (accountEmail ?? "").Trim().ToLowerInvariant();
        ProjectCloudLink cloud = project.Cloud;
        StudioPendingWork all = StudioPendingWork.Of(project);
        if (email.Length == 0)
            return new ProjectPendingChanges(all.Total, 0); // nobody is signed in to ask about: say all of it

        bool ownAtd = project.Foundation.PlanningTask.Documents.Any(document =>
            document.Category.Equals(ProjectDocumentCategories.ApprovedPlanningTask, StringComparison.OrdinalIgnoreCase) &&
            document.IsAvailable &&
            StudioAuxiliarySourceLocalityPolicy.IsLocalDocument(project, document, email, deviceFingerprint, hasVerifiedPayload: true));
        bool ownPictures = project.Visualizations.ImagesForProject(project.ProjectId).Any(image =>
            StudioAuxiliarySourceLocalityPolicy.IsLocalVisualizationImage(project, image, email, deviceFingerprint, hasVerifiedPayload: true));
        HashSet<string> sendable = StudioAlbumRendererMigration
            .SelectLocallyRenderableComponents(
                project,
                cloud.SharedAlbumComponents ?? [],
                email,
                ownAtd,
                ownPictures,
                ProjectCloudSyncAuthority.CanManageCanonicalMetadata(cloud, email))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        int others = (cloud.PendingAlbumComponentCodes ?? []).Count(code => !sendable.Contains(code)) +
            StudioPendingWork.BlockedByPermission(project, email).Total;
        return new ProjectPendingChanges(Math.Max(0, all.Total - others), others);
    }
}
