namespace ErkS.Platform.Core;

/// <summary>
/// Resolves the single contributor who may edit the Studio-generated location
/// scheme and surroundings overview. The controlling source remains local;
/// Cloud stores only its stable identity and current custodian.
/// </summary>
public sealed record ProjectSiteContextEditAuthority(
    bool CanEdit,
    string SourceId,
    string SourceKey,
    string OwnerEmail,
    string Message,
    string SourceOwnerEmail = "");

public sealed record ProjectSiteContextSourceLock(
    string SourceKey,
    string OwnerEmail,
    string SourceOwnerEmail = "");

public static class ProjectSiteContextEditingPolicy
{
    public const string SiteContextComponentKind = "SiteContext";

    public static ProjectSiteContextSourceLock? ResolveCanonicalSourceLock(
        ProjectWorkspace project)
    {
        ArgumentNullException.ThrowIfNull(project);
        ProjectCloudAlbumComponentReference? component =
            (project.Cloud?.SharedAlbumComponents ?? [])
            .FirstOrDefault(item =>
                item.Code.Equals(
                    ProjectCloudSyncMetadata.SiteContextComponentCode,
                    StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(item.SourceKey));
        if (component is null)
            return null;

        string sourceKey = component.SourceKey.Trim();
        string sourceOwnerEmail = NormalizeEmail(component.OwnerEmail);
        ProjectCloudSourceReference? sharedSource = ResolveSharedSource(
            project,
            sourceKey,
            sourceOwnerEmail);
        ProjectSourceOwner lockOwner = ProjectSourceOwnership.Of(sharedSource);
        if (!lockOwner.IsPersonOwned)
        {
            // A seat owns it, or its kind is unreadable. Either way no email
            // belongs in this lock: the component's own OwnerEmail is a local
            // value and naming it here would put a person on a seat's source.
            return new ProjectSiteContextSourceLock(sourceKey, "", "");
        }
        if (!string.IsNullOrWhiteSpace(sharedSource?.RegisteredBy))
            sourceOwnerEmail = NormalizeEmail(sharedSource.RegisteredBy);
        string currentCustodian = EffectiveController(sharedSource);
        if (string.IsNullOrWhiteSpace(currentCustodian))
            currentCustodian = sourceOwnerEmail;
        return new ProjectSiteContextSourceLock(
            sourceKey,
            currentCustodian,
            sourceOwnerEmail);
    }

    /// <summary>
    /// True when the lock names a source this project holds in NEITHER list -
    /// not locally, and not in the cloud mirror.
    /// </summary>
    /// <remarks>
    /// 🔴 THIS STATE HAS NO EXIT, WHICH IS WHY IT NEEDS ITS OWN WORDS. A source
    /// can be removed from a project after its site-context page has been built
    /// and merged into a cloud album revision: the component survives, carrying
    /// a sourceKey nothing can match again. Measured in the owner's own project
    /// on 2026-09-27 - key 43e90b07…, component owned by them, album R22.
    ///
    /// Telling that reader the source "is not connected on this device" - the
    /// wording for a source that exists elsewhere - sends them looking for a
    /// machine to connect. Absent from the mirror is NOT proof a source never
    /// existed, so this asks about both lists and says only what it can see.
    /// </remarks>
    public static bool CanonicalSourceIsGoneFromProject(ProjectWorkspace project)
    {
        ArgumentNullException.ThrowIfNull(project);
        ProjectSiteContextSourceLock? sourceLock = ResolveCanonicalSourceLock(project);
        if (sourceLock is null || string.IsNullOrWhiteSpace(sourceLock.SourceKey))
            return false;

        string key = sourceLock.SourceKey.Trim();
        bool heldLocally = (project.Sources ?? []).Any(source =>
            ProjectCloudSyncMetadata.CloudSourceKey(source).Equals(
                key,
                StringComparison.OrdinalIgnoreCase));
        bool heldInMirror = (project.Cloud?.SharedSources ?? []).Any(shared =>
            (shared.SourceKey ?? "").Trim().Equals(key, StringComparison.OrdinalIgnoreCase) ||
            (shared.SourceId ?? "").Trim().Equals(key, StringComparison.OrdinalIgnoreCase));
        return !heldLocally && !heldInMirror;
    }

    public static bool MatchesCanonicalSource(
        ProjectWorkspace project,
        ProjectDesignSource source)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(source);
        ProjectSiteContextSourceLock? sourceLock = ResolveCanonicalSourceLock(project);
        if (sourceLock is null)
            return true;

        string sourceKey = ProjectCloudSyncMetadata.CloudSourceKey(source);
        if (!sourceKey.Equals(sourceLock.SourceKey, StringComparison.OrdinalIgnoreCase))
            return false;
        string sourceOwnerEmail = string.IsNullOrWhiteSpace(sourceLock.SourceOwnerEmail)
            ? sourceLock.OwnerEmail
            : sourceLock.SourceOwnerEmail;
        if (string.IsNullOrWhiteSpace(sourceOwnerEmail))
            return true;
        return ProjectCloudSyncMetadata.CloudOwnerEmail(source).Equals(
            sourceOwnerEmail,
            StringComparison.OrdinalIgnoreCase);
    }

    public static ProjectSiteContextEditAuthority Resolve(
        ProjectWorkspace project,
        string? currentUserEmail)
    {
        ArgumentNullException.ThrowIfNull(project);
        string currentEmail = NormalizeEmail(currentUserEmail);
        ProjectSiteBoundary boundary = project.SiteContext?.Boundary ?? new ProjectSiteBoundary();
        string boundarySourceId = boundary.HasGeometry
            ? boundary.SourceId?.Trim() ?? ""
            : "";

        ProjectSiteContextSourceLock? sourceLock = ResolveCanonicalSourceLock(project);
        string canonicalSourceKey = sourceLock?.SourceKey ?? "";
        string canonicalOwnerEmail = sourceLock?.OwnerEmail ?? "";
        string canonicalSourceOwnerEmail = sourceLock?.SourceOwnerEmail ?? "";

        ProjectDesignSource? localSource = ResolveLocalSource(
            project,
            boundarySourceId,
            canonicalSourceKey,
            canonicalSourceOwnerEmail,
            currentEmail);
        if (localSource is null)
        {
            // Three states, three sentences. The middle one used to wear the
            // last one's words, and it is the only one of the three whose exit
            // is not "connect the source" - because there is no longer a source
            // to connect.
            string message;
            if (string.IsNullOrWhiteSpace(canonicalSourceKey))
            {
                message =
                    "AutoCAD/CityGen эсвэл Erk-S CAD эх үүсвэрээ Ерөнхий төлөвлөгөө гэж ангилсны дараа " +
                    "байршлын зураг засах эрх нээгдэнэ.";
            }
            else if (CanonicalSourceIsGoneFromProject(project))
            {
                message =
                    "Байршлын зураг түгжсэн ерөнхий төлөвлөгөөний эх үүсвэр төслөөс " +
                    "хасагдсан байна. Шинэ ерөнхий төлөвлөгөөний эх үүсвэрээр дахин " +
                    "эзэмших хэрэгтэй.";
            }
            else
            {
                message =
                    "Энэ байршлын зурагт хамаарах ерөнхий төлөвлөгөөний эх үүсвэр " +
                    "энэ төхөөрөмжид холбогдоогүй байна.";
            }

            return Denied(
                message,
                sourceKey: canonicalSourceKey,
                ownerEmail: canonicalOwnerEmail);
        }
        if (!CityGenProjectSiteManifestContract.IsSiteSourceKind(localSource.Kind))
        {
            return Denied(
                "Байршлын схемийг зөвхөн AutoCAD/CityGen эсвэл Erk-S CAD ерөнхий төлөвлөгөөний эх үүсвэрээс удирдана.",
                localSource.Id,
                ProjectCloudSyncMetadata.CloudSourceKey(localSource));
        }
        if (ProjectDesignSourceClassification.IsExplicitlyBuilding(localSource))
        {
            return Denied(
                "Барилгын зураг гэж ангилсан эх үүсвэр байршлын схемийг удирдахгүй.",
                localSource.Id,
                ProjectCloudSyncMetadata.CloudSourceKey(localSource));
        }

        string sourceKey = ProjectCloudSyncMetadata.CloudSourceKey(localSource).Trim();
        if (!string.IsNullOrWhiteSpace(canonicalSourceKey) &&
            !sourceKey.Equals(canonicalSourceKey, StringComparison.OrdinalIgnoreCase))
        {
            return Denied(
                "Байршлын зураг өөр ерөнхий төлөвлөгөөний эх үүсвэрт түгжигдсэн байна.",
                localSource.Id,
                canonicalSourceKey,
                canonicalOwnerEmail);
        }
        bool matchesBoundary = !string.IsNullOrWhiteSpace(boundarySourceId) &&
                               (localSource.Id.Equals(
                                    boundarySourceId,
                                    StringComparison.OrdinalIgnoreCase) ||
                                sourceKey.Equals(
                                    boundarySourceId,
                                    StringComparison.OrdinalIgnoreCase));
        if (sourceLock is null &&
            !matchesBoundary &&
            !ProjectDesignSourceClassification.IsGeneralPlan(localSource))
        {
            return Denied(
                "Эх үүсвэрийг Ерөнхий төлөвлөгөө гэж ангилсны дараа байршлын зураг засна.",
                localSource.Id,
                sourceKey);
        }

        ProjectCloudSourceReference? sharedSource = ResolveSharedSource(
            project,
            sourceKey,
            canonicalSourceOwnerEmail);

        // Ownership is asked BEFORE the fallback chain below, because that
        // chain cannot express "a seat owns this". It walks registry owner ->
        // canonical owner -> the email stored in the LOCAL file, and on a
        // bot-owned row the first two are empty by the server's design, so it
        // ended at a local value - usually this very machine's user - and the
        // gate then compared that against the same user and let them through.
        // A person would have been told they controlled a seat's drawing.
        ProjectSourceOwner owner = ProjectSourceOwnership.Of(sharedSource);
        if (owner.IsBotOwned)
        {
            return Denied(
                "Энэ ерөнхий төлөвлөгөөний эх үүсвэрийг байгууллагын бот суудал эзэмшдэг. " +
                "Байршлын схемийг тухайн суудлаас засна.",
                localSource.Id,
                sourceKey);
        }
        if (owner.IsUnknownKind)
        {
            return Denied(
                "Энэ эх үүсвэрийн эзэмшигчийн төрлийг энэ хувилбар танихгүй байна. Studio-г шинэчилнэ үү.",
                localSource.Id,
                sourceKey);
        }

        string ownerEmail = EffectiveController(sharedSource);
        if (string.IsNullOrWhiteSpace(ownerEmail))
            ownerEmail = canonicalOwnerEmail;
        if (string.IsNullOrWhiteSpace(ownerEmail))
            ownerEmail = ProjectCloudSyncMetadata.CloudOwnerEmail(localSource);
        string sourceOwnerEmail = NormalizeEmail(sharedSource?.RegisteredBy);
        if (string.IsNullOrWhiteSpace(sourceOwnerEmail))
            sourceOwnerEmail = canonicalSourceOwnerEmail;
        if (string.IsNullOrWhiteSpace(sourceOwnerEmail))
            sourceOwnerEmail = ProjectCloudSyncMetadata.CloudOwnerEmail(localSource);

        bool cloudProject =
            project.Cloud?.Origin.Equals(ProjectOrigins.Cloud, StringComparison.OrdinalIgnoreCase) == true &&
            !string.IsNullOrWhiteSpace(project.Cloud.ServerProjectId);
        if (cloudProject && string.IsNullOrWhiteSpace(currentEmail))
        {
            return Denied(
                "Cloud төслийн байршлын зургийг засахын өмнө бүртгэлээрээ нэвтэрнэ үү.",
                localSource.Id,
                sourceKey,
                ownerEmail);
        }
        if (cloudProject &&
            !string.IsNullOrWhiteSpace(ownerEmail) &&
            !ownerEmail.Equals(currentEmail, StringComparison.OrdinalIgnoreCase))
        {
            return Denied(
                $"Байршлын схемийг ерөнхий төлөвлөгөөний эх үүсвэр хариуцсан {ownerEmail} хэрэглэгч засна.",
                localSource.Id,
                sourceKey,
                ownerEmail);
        }

        if (string.IsNullOrWhiteSpace(ownerEmail))
            ownerEmail = currentEmail;
        return new ProjectSiteContextEditAuthority(
            true,
            localSource.Id,
            sourceKey,
            ownerEmail,
            "Ерөнхий төлөвлөгөөний эх үүсвэрээс байршлын схем засах эрх нээгдсэн.",
            sourceOwnerEmail);
    }

    private static ProjectDesignSource? ResolveLocalSource(
        ProjectWorkspace project,
        string boundarySourceId,
        string canonicalSourceKey,
        string canonicalOwnerEmail,
        string currentUserEmail)
    {
        List<ProjectDesignSource> candidates = (project.Sources ?? [])
            .Where(source => CityGenProjectSiteManifestContract.IsSiteSourceKind(source.Kind))
            .ToList();
        if (!string.IsNullOrWhiteSpace(canonicalSourceKey))
        {
            List<ProjectDesignSource> matches = candidates
                .Where(source => ProjectCloudSyncMetadata.CloudSourceKey(source).Equals(
                    canonicalSourceKey,
                    StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (!string.IsNullOrWhiteSpace(canonicalOwnerEmail))
            {
                ProjectDesignSource? owned = matches.FirstOrDefault(source =>
                    ProjectCloudSyncMetadata.CloudOwnerEmail(source).Equals(
                        canonicalOwnerEmail,
                        StringComparison.OrdinalIgnoreCase));
                if (owned is not null)
                    return owned;
            }
            ProjectDesignSource? current = matches.FirstOrDefault(source =>
                source.Id.Equals(boundarySourceId, StringComparison.OrdinalIgnoreCase));
            return current ?? (matches.Count == 1 ? matches[0] : null);
        }

        ProjectDesignSource? boundarySource = candidates.FirstOrDefault(source =>
            source.Id.Equals(boundarySourceId, StringComparison.OrdinalIgnoreCase) ||
            ProjectCloudSyncMetadata.CloudSourceKey(source).Equals(
                boundarySourceId,
                StringComparison.OrdinalIgnoreCase));
        if (boundarySource is not null)
            return boundarySource;

        List<ProjectDesignSource> generalPlanSources = candidates
            .Where(ProjectDesignSourceClassification.IsGeneralPlan)
            .ToList();
        if (!string.IsNullOrWhiteSpace(currentUserEmail))
        {
            ProjectDesignSource? controlled = generalPlanSources
                .Where(source => ResolveSourceController(project, source).Equals(
                    currentUserEmail,
                    StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(source => source.LastPackageAtUtc ?? source.CreatedAtUtc)
                .ThenBy(source => source.Id, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (controlled is not null)
                return controlled;
        }

        return generalPlanSources.Count == 1 ? generalPlanSources[0] : null;
    }

    private static string ResolveSourceController(
        ProjectWorkspace project,
        ProjectDesignSource source)
    {
        string localOwner = ProjectCloudSyncMetadata.CloudOwnerEmail(source);
        ProjectCloudSourceReference? sharedSource = ResolveSharedSource(
            project,
            ProjectCloudSyncMetadata.CloudSourceKey(source),
            localOwner);
        string controller = EffectiveController(sharedSource);
        return string.IsNullOrWhiteSpace(controller) ? localOwner : controller;
    }

    private static ProjectCloudSourceReference? ResolveSharedSource(
        ProjectWorkspace project,
        string sourceKey,
        string canonicalOwnerEmail)
    {
        List<ProjectCloudSourceReference> matches = (project.Cloud?.SharedSources ?? [])
            .Where(source =>
                source.SourceKey.Equals(sourceKey, StringComparison.OrdinalIgnoreCase) &&
                !source.Status.Equals("Retired", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (!string.IsNullOrWhiteSpace(canonicalOwnerEmail))
        {
            ProjectCloudSourceReference? exact = matches.FirstOrDefault(source =>
                NormalizeEmail(source.RegisteredBy).Equals(
                    canonicalOwnerEmail,
                    StringComparison.OrdinalIgnoreCase)) ??
                matches.FirstOrDefault(source =>
                    NormalizeEmail(source.OwnerEmail).Equals(
                        canonicalOwnerEmail,
                        StringComparison.OrdinalIgnoreCase));
            if (exact is not null)
                return exact;
        }
        return matches.Count == 1 ? matches[0] : null;
    }

    /// <summary>
    /// Empty means "no PERSON controls this", which on a bot-owned source is
    /// the truth and not an absence. Callers ask
    /// <see cref="ProjectSourceOwnership.Of"/> first.
    /// </summary>
    private static string EffectiveController(ProjectCloudSourceReference? source) =>
        ProjectSourceOwnership.ControllingPersonEmail(source);

    private static ProjectSiteContextEditAuthority Denied(
        string message,
        string sourceId = "",
        string sourceKey = "",
        string ownerEmail = "") => new(
        false,
        sourceId,
        sourceKey,
        ownerEmail,
        message);

    private static string NormalizeEmail(string? value) =>
        (value ?? "").Trim().ToLowerInvariant();
}
