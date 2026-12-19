using ErkS.Platform.Core;

namespace ErkS.Studio.App.Tests;

public sealed class StudioCardPendingWorkTests
{
    private const string Me = "me@example.com";

    private static ProjectWorkspace Project(bool admin)
    {
        var project = new ProjectWorkspace();
        project.Cloud.Origin = ProjectOrigins.Cloud;
        project.Cloud.ServerProjectId = "p1";
        project.Cloud.PermissionSnapshotAccountEmail = Me;
        project.Cloud.CurrentUserRoles = admin ? ["ProjectAdmin"] : [];
        project.Cloud.CanonicalTitleBlockPending = true;
        project.Cloud.SharedAlbumComponents = [new() { Code = "generated:cover" }];
        project.Cloud.PendingAlbumComponentCodes = ["generated:cover", "somebody-elses-sheet"];
        return project;
    }

    [Fact]
    public void WORKOnlySomebodyElseMaySendIsNotCalledUnsent()
    {
        Assert.Equal(new ProjectPendingChanges(0, 3), StudioCardPendingWork.Split(Project(admin: false), Me, "device"));
        Assert.Equal(new ProjectPendingChanges(2, 1), StudioCardPendingWork.Split(Project(admin: true), Me, "device"));
        Assert.Equal(new ProjectPendingChanges(3, 0), StudioCardPendingWork.Split(Project(admin: true), "", "device"));
    }

    [Fact]
    public void APENDINGStatusCausedOnlyByOthersWorkIsNotThisComputersDebt()
    {
        ProjectSyncState Of(int mine, int others) =>
            ProjectStorageState.OfCloud(true, true, true, ProjectSyncStatuses.Pending, mine, "A", "A", others).Sync;
        Assert.Equal(ProjectSyncState.UpToDate, Of(0, 4));
        Assert.Equal(ProjectSyncState.ChangesToSend, Of(0, 0)); // pending for a reason nobody counted: still said
        Assert.Equal(ProjectSyncState.ChangesToSend, Of(1, 4));
    }
}
