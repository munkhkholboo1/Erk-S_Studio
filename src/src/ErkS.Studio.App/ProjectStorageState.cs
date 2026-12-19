namespace ErkS.Studio;

/// <summary>Where a project is kept: the one thing two projects of the same name must never be confused about.</summary>
internal enum ProjectStorage
{
    ThisComputer,
    Cloud,
    CloudShared,
}

/// <summary>How far this computer's copy and the cloud agree, as far as it is really known.</summary>
internal enum ProjectSyncState
{
    /// <summary>Kept on this computer alone: there is nothing to agree with.</summary>
    None,
    UpToDate,
    ChangesToSend,
    NewerInCloud,
    Failed,
    NotDownloaded,
    OfflineCopy,

    /// <summary>Never level with the cloud since the copy was made: not called up to date.</summary>
    Unchecked,
}

internal sealed record ProjectStorageState(ProjectStorage Storage, ProjectSyncState Sync, int ChangesToSend)
{
    public static readonly ProjectStorageState Local = new(ProjectStorage.ThisComputer, ProjectSyncState.None, 0);

    public string StorageLabel => Storage switch
    {
        ProjectStorage.ThisComputer => "Энэ компьютер",
        ProjectStorage.CloudShared => "Үүлэн · Хамтын",
        _ => "Үүлэн",
    };

    public string SyncLabel => Sync switch
    {
        ProjectSyncState.UpToDate => "Шинэчлэгдсэн",
        ProjectSyncState.ChangesToSend => ChangesToSend > 0 ? $"{ChangesToSend} өөрчлөлт илгээгдээгүй" : "Илгээгдээгүй өөрчлөлттэй",
        ProjectSyncState.NewerInCloud => "Үүлэнд шинэ өөрчлөлт",
        ProjectSyncState.Failed => "Илгээлт дуусаагүй",
        ProjectSyncState.NotDownloaded => "Татаж аваагүй",
        ProjectSyncState.OfflineCopy => "Офлайн хуулбар",
        ProjectSyncState.Unchecked => "Үүлэнтэй тулгаагүй",
        _ => "",
    };

    /// <param name="syncStatus">What the copy on this computer last recorded (ProjectSyncStatuses).</param>
    /// <param name="levelToken">The cloud's token when this copy was last level with it.</param>
    /// <param name="cloudToken">The cloud's token now; empty when the cloud could not be asked.</param>
    /// <param name="changesOthersSend">Waiting work only another member may send: it explains a Pending status, it is not owed here.</param>
    public static ProjectStorageState OfCloud(
        bool shared,
        bool hasLocalCopy,
        bool cloudAnswered,
        string syncStatus,
        int changesToSend,
        string levelToken,
        string cloudToken,
        int changesOthersSend = 0)
    {
        ProjectStorage storage = shared ? ProjectStorage.CloudShared : ProjectStorage.Cloud;
        ProjectSyncState state;
        if (!hasLocalCopy)
            state = ProjectSyncState.NotDownloaded;
        else if (Is(syncStatus, "Conflict") || Is(syncStatus, "Error"))
            state = ProjectSyncState.Failed;
        // Work that has not left this computer is said even offline: it is what can be lost.
        else if (changesToSend > 0 || (Is(syncStatus, "Pending") && changesOthersSend == 0) || Is(syncStatus, "Syncing"))
            state = ProjectSyncState.ChangesToSend;
        else if (!cloudAnswered)
            state = ProjectSyncState.OfflineCopy;
        else if (levelToken.Length == 0 || cloudToken.Length == 0)
            state = ProjectSyncState.Unchecked;
        else
            state = levelToken.Equals(cloudToken, StringComparison.Ordinal) ? ProjectSyncState.UpToDate : ProjectSyncState.NewerInCloud;
        return new ProjectStorageState(storage, state, Math.Max(0, changesToSend));
    }

    private static bool Is(string status, string name) => name.Equals(status, StringComparison.OrdinalIgnoreCase);
}
