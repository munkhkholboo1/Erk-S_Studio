using ErkS.Platform.Core;

namespace ErkS.Studio.App.Tests;

/// <summary>What a project's card claims about where it is kept and whether it has been sent.</summary>
public sealed class ProjectStorageStateTests
{
    private static ProjectSyncState Of(string status = "Synced", int changes = 0, string level = "A", string cloud = "A", bool copy = true, bool answered = true) =>
        ProjectStorageState.OfCloud(false, copy, answered, status, changes, level, cloud).Sync;

    [Fact]
    public void UPTODATEIsSaidOnlyWhenTheCloudAnsweredTheSame()
    {
        Assert.Equal(ProjectSyncState.UpToDate, Of());
        Assert.Equal(ProjectSyncState.NewerInCloud, Of(cloud: "B"));
        Assert.Equal(ProjectSyncState.Unchecked, Of(level: ""));
        Assert.Equal(ProjectSyncState.Unchecked, Of(cloud: ""));
        Assert.Equal(ProjectSyncState.OfflineCopy, Of(answered: false));
        Assert.Equal(ProjectSyncState.NotDownloaded, Of(copy: false));
    }

    [Fact]
    public void WORKNotSentIsSaidFirstEvenOffline()
    {
        Assert.Equal(ProjectSyncState.ChangesToSend, Of(changes: 3, cloud: "B"));
        Assert.Equal(ProjectSyncState.ChangesToSend, Of(changes: 3, answered: false));
        Assert.Equal(ProjectSyncState.ChangesToSend, Of(status: ProjectSyncStatuses.Pending));
        Assert.Equal(ProjectSyncState.Failed, Of(status: ProjectSyncStatuses.Conflict, changes: 3));
        Assert.Equal("3 өөрчлөлт илгээгдээгүй", ProjectStorageState.OfCloud(true, true, true, "Synced", 3, "A", "A").SyncLabel);
    }

    [Fact]
    public void THEThreePlacesAreNamedApart()
    {
        Assert.Equal("Энэ компьютер", ProjectStorageState.Local.StorageLabel);
        Assert.Equal("", ProjectStorageState.Local.SyncLabel);
        Assert.Equal("Үүлэн", ProjectStorageState.OfCloud(false, true, true, "Synced", 0, "A", "A").StorageLabel);
        Assert.Equal("Үүлэн · Хамтын", ProjectStorageState.OfCloud(true, true, true, "Synced", 0, "A", "A").StorageLabel);
    }

    [Fact]
    public void TIMEIsSaidTheWayAPersonSaysIt()
    {
        var now = new DateTimeOffset(new DateTime(2026, 12, 19, 14, 0, 0, DateTimeKind.Local));
        Assert.Equal("2 цагийн өмнө", ShellView.Ago(now.AddHours(-2), now));
        Assert.Equal("Өчигдөр", ShellView.Ago(now.AddHours(-20), now));
        Assert.Equal("3 өдрийн өмнө", ShellView.Ago(now.AddDays(-3), now));
        Assert.Equal("2026-11-01", ShellView.Ago(new DateTimeOffset(new DateTime(2026, 11, 1, 9, 0, 0, DateTimeKind.Local)), now));
        Assert.Equal("", ShellView.Ago(default, now));
    }
}
