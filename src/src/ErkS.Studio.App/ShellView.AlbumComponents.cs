using System.IO;
using ErkS.Platform.Core;
using ErkS.Platform.Pdf;

namespace ErkS.Studio;

internal sealed partial class ShellView
{
    private AlbumBuildResult BuildAlbumContributionSnapshot(string workFolder)
    {
        AlbumProject buildProject = state.CreateAlbumBuildProject(
            reconcileLinkedProjectAssets: false);
        string ownerEmail = CurrentCloudOwnerEmail();
        PlanningTaskInformation planningTask = buildProject.PlanningTask;
        buildProject.PlanningTask = new PlanningTaskInformation
        {
            AtdNumber = planningTask.AtdNumber,
            IssuedAtUtc = planningTask.IssuedAtUtc,
            IssuingAuthorityName = planningTask.IssuingAuthorityName,
            Status = planningTask.Status,
            Summary = planningTask.Summary,
            Requirements = planningTask.Requirements.ToList(),
            Documents = planningTask.Documents
                .Where(document => IsDocumentOwnedBy(document, ownerEmail) &&
                    !document.IsCloudPlaceholder)
                .Select(document => document.Clone())
                .ToList(),
            ServerDocumentId = planningTask.ServerDocumentId,
            ServerDocumentVersion = planningTask.ServerDocumentVersion,
            DocumentCloudSyncStatus = planningTask.DocumentCloudSyncStatus,
            AuthorityMembers = planningTask.AuthorityMembers.ToList(),
        };
        HashSet<string> availableSheetKeys = state.Library.Snapshot()
            .Select(sheet => sheet.Key)
            .ToHashSet(StringComparer.Ordinal);
        AlbumDefinition album = buildProject.Album;
        buildProject.Album = new AlbumDefinition
        {
            Title = album.Title,
            TemplateId = album.TemplateId,
            GeneralPlanIsTheSet = album.GeneralPlanIsTheSet,
            DefaultRoleAssignments = (album.DefaultRoleAssignments ?? [])
                .Select(assignment => assignment.Clone())
                .ToList(),
            // Without this the contributed pages are drawn on a default page
            // instead of the album's own format: the cover and the drawing list
            // came out A4 with a concept corner table, and those are the pages
            // that were uploaded and became the shared album.
            GeneratedPageFormat = album.GeneratedPageFormat,
            InferredPageFormat = album.InferredPageFormat,
            GeneratedFormatHash = album.GeneratedFormatHash,
            IncludeCover = album.IncludeCover,
            IncludeTableOfContents = album.IncludeTableOfContents,
            Composition = album.Composition.ToList(),
            Sections = album.Sections.Select(section => new AlbumSection
            {
                Id = section.Id,
                Title = section.Title,
                SheetKeys = section.SheetKeys
                    .Where(availableSheetKeys.Contains)
                    .ToList(),
            }).ToList(),
            Pages = album.Pages
                .Where(page => availableSheetKeys.Contains(page.SheetKey))
                .ToList(),
            // The 01's explanatory note, composition and indicators travel with
            // the album that is uploaded; without them the shared album's front
            // matter was blank (Batnasan, 2026-10-20).
            FrontMatter = (album.FrontMatter ?? new WorkingDrawingFrontMatter()).Clone(),
        };

        Directory.CreateDirectory(workFolder);
        return state.Builder.Build(
            buildProject,
            state.Library,
            Path.Combine(workFolder, "contribution-snapshot.pdf"));
    }

    private bool TryDeferSourceRefreshAlbumBuild(
        StudioWorkspaceOperation operation,
        AlbumBuildException buildException,
        string? statusPrefix,
        out Exception? localValidationFailure)
    {
        localValidationFailure = null;
        IEnumerable<string> albumSheetKeys = state.Album.Pages.Count > 0
            ? state.Album.Pages.Select(page => page.SheetKey)
            : state.Album.Sections.SelectMany(section => section.SheetKeys);
        IReadOnlyList<ProjectDesignSource> localSources =
            StudioSourceRefreshScope.OwnedSources(
                state.Project,
                account.Current?.Email,
                StudioDeviceIdentity.Fingerprint);
        IEnumerable<string> knownCloudSourceIdentities =
            state.Project.Sources.Select(source => source.Id)
                .Concat((state.Project.Cloud.SharedSources ?? [])
                    .SelectMany(source => new[]
                    {
                        source.SourceKey,
                        source.SourceId,
                    }));
        bool cloudLinked =
            state.Project.Cloud.Origin.Equals(
                ProjectOrigins.Cloud,
                StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(state.Project.Cloud.ServerProjectId);
        StudioSourceRefreshAlbumResolution resolution =
            StudioSourceRefreshAlbumPolicy.Resolve(
                operation,
                cloudLinked,
                HasCurrentCloudAlbumPreview(),
                albumSheetKeys,
                state.Library.VerifiedSnapshot().Select(sheet => sheet.Key),
                localSources.Select(source => source.Id),
                knownCloudSourceIdentities,
                buildException.Issues);
        if (!resolution.ShouldDefer)
            return false;

        if (!TryValidateLocalAlbumContribution(
                "source-refresh-validation",
                out AlbumBuildResult localBuild,
                out localValidationFailure))
        {
            return false;
        }

        string? currentPreview = ResolveCurrentProjectAlbumPath();
        string previewMessage =
            !string.IsNullOrWhiteSpace(currentPreview) && File.Exists(currentPreview)
                ? "Одоогийн canonical album preview хэвээр үлдлээ."
                : "Canonical album preview энэ төхөөрөмжид хараахан татагдаагүй.";
        string deferredMessage =
            operation == StudioWorkspaceOperation.LocalPdfPageEdit
                ? $"PDF хуудасны засвар болон локал component баталгаажиж хадгалагдлаа: {localBuild.SheetCount} sheet. " +
                  $"{resolution.UnavailableCloudSheetKeys.Count} cloud-only sheet-ийн локал PDF байхгүй тул " +
                  $"canonical merge Cloud Sync хүртэл pending хэвээр үлдлээ. {previewMessage} " +
                  $"[reason: {resolution.ReasonCode}]"
                : $"Локал contribution баталгаажиж хадгалагдлаа: {localBuild.SheetCount} sheet. " +
                  $"{resolution.UnavailableCloudSheetKeys.Count} cloud-only sheet-ийн локал PDF байхгүй тул " +
                  $"album rebuild Cloud Sync хүртэл хойшлогдлоо. {previewMessage} " +
                  $"[reason: {resolution.ReasonCode}]";
        SetStatus(string.IsNullOrWhiteSpace(statusPrefix)
            ? deferredMessage
            : $"{statusPrefix}. {deferredMessage}");
        return true;
    }

    private bool TryDeferLocalPdfPageEditWithoutCanonical(
        StudioPdfPageEditAlbumRouteDecision route,
        string? statusPrefix,
        out Exception? localValidationFailure)
    {
        if (!TryValidateLocalAlbumContribution(
                "pdf-page-edit-validation",
                out AlbumBuildResult localBuild,
                out localValidationFailure))
        {
            return false;
        }

        string? currentPreview = ResolveCurrentProjectAlbumPath();
        string previewMessage =
            !string.IsNullOrWhiteSpace(currentPreview) && File.Exists(currentPreview)
                ? "Одоогийн canonical album preview болон Cloud-only component-үүд хэвээр үлдлээ."
                : "Canonical album preview энэ төхөөрөмжид хараахан татагдаагүй.";
        string deferredMessage =
            $"PDF хуудасны засвар болон локал component баталгаажиж хадгалагдлаа: {localBuild.SheetCount} sheet. " +
            $"{route.CloudOnlyComponentCount} Cloud-only component локал payload-гүй, usable canonical manifest байхгүй тул " +
            $"full-local partial album үүсгээгүй. {previewMessage} Cloud Sync canonical merge-ийг дуусгана. " +
            "[reason: pdf_page_edit_cloud_album_deferred]";
        SetStatus(string.IsNullOrWhiteSpace(statusPrefix)
            ? deferredMessage
            : $"{statusPrefix}. {deferredMessage}");
        return true;
    }

    private bool TryDeferSourceRefreshWithoutCanonicalUnion(
        int cloudOnlySourceComponentCount,
        string? statusPrefix,
        out Exception? localValidationFailure)
    {
        if (!TryValidateLocalAlbumContribution(
                "source-refresh-validation",
                out AlbumBuildResult localBuild,
                out localValidationFailure))
        {
            return false;
        }

        string? currentPreview = ResolveCurrentProjectAlbumPath();
        string previewMessage =
            !string.IsNullOrWhiteSpace(currentPreview) && File.Exists(currentPreview)
                ? "Одоогийн canonical album preview болон бусад Cloud component-үүд хэвээр үлдлээ."
                : "Canonical album preview энэ төхөөрөмжид хараахан татагдаагүй.";
        string deferredMessage =
            $"Локал эх үүсвэрийн contribution баталгаажиж хадгалагдлаа: {localBuild.SheetCount} sheet. " +
            $"Өөр оролцогчийн {cloudOnlySourceComponentCount} Cloud component локал payload-гүй, " +
            $"usable canonical manifest байхгүй тул local-only album-аар солиогүй. {previewMessage} " +
            "Cloud Sync локал өөрчлөлтийг илгээж, бусад Cloud өөрчлөлтийг татан canonical merge-ийг дуусгана. " +
            "[reason: source_refresh_cloud_components_deferred]";
        SetStatus(string.IsNullOrWhiteSpace(statusPrefix)
            ? deferredMessage
            : $"{statusPrefix}. {deferredMessage}");
        return true;
    }

    private bool TryValidateLocalAlbumContribution(
        string validationPurpose,
        out AlbumBuildResult localBuild,
        out Exception? validationFailure)
    {
        string validationFolder = Path.Combine(
            state.ResolveOutputFolder(),
            "cloud-local",
            validationPurpose,
            Guid.NewGuid().ToString("N"));
        localBuild = null!;
        validationFailure = null;
        try
        {
            // Build only locally verified pages so missing collaborator payloads
            // cannot hide a corrupt local PDF or replace the canonical preview.
            localBuild = BuildAlbumContributionSnapshot(validationFolder);
            state.SaveProject();
            return true;
        }
        catch (Exception exception)
        {
            validationFailure = exception;
            return false;
        }
        finally
        {
            try
            {
                if (Directory.Exists(validationFolder))
                    Directory.Delete(validationFolder, recursive: true);
            }
            catch (IOException)
            {
                // Validation output is disposable cache; cleanup is best effort.
            }
            catch (UnauthorizedAccessException)
            {
                // Validation succeeded, so cleanup must not turn it into failure.
            }
        }
    }

    private List<StudioCloudAlbumSection> CreateCanonicalComponentManifest(
        AlbumBuildResult build,
        IReadOnlyList<StudioCloudSourcePackage> activeServerSources,
        IReadOnlyList<StudioCloudAlbumSection>? existingManifest = null)
    {
        string ownerEmail = CurrentCloudOwnerEmail();
        bool hasOwnedAtd = HasOwnedAtdDocuments(ownerEmail);
        bool hasVisualizations = HasLocalVisualizationImages();
        IReadOnlyDictionary<string, int> sourceOrder =
            StudioAlbumComponentOrderPolicy.CreateStableSourceOrder(
                activeServerSources);
        Dictionary<string, StudioCloudAlbumSection> existingByCode = (existingManifest ?? [])
            .Where(item => !string.IsNullOrWhiteSpace(item.Code))
            .GroupBy(
                item => StudioAlbumComponentIdentity.CanonicalComponentCode(
                    state.Project,
                    item.Code),
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        var merged = new Dictionary<string, StudioCloudAlbumSection>(StringComparer.OrdinalIgnoreCase);
        foreach (AlbumBuildComponent component in build.Components)
        {
            AlbumComponentIdentity identity = CanonicalAlbumComponentIdentity(
                component,
                ownerEmail,
                hasOwnedAtd,
                hasVisualizations,
                existingByCode);
            string code = identity.Code;
            existingByCode.TryGetValue(code, out StudioCloudAlbumSection? existing);
            string sectionKey = (component.SectionKey ?? "").Trim();
            string sequenceKey = (component.SequenceKey ?? "").Trim();
            if (StudioAlbumComponentIdentity.TryGetSourceSlice(
                    code,
                    out string decodedSectionKey,
                    out string decodedSequenceKey))
            {
                if (string.IsNullOrWhiteSpace(sectionKey))
                    sectionKey = decodedSectionKey;
                if (string.IsNullOrWhiteSpace(sequenceKey))
                    sequenceKey = decodedSequenceKey;
            }
            else if (ProjectCloudSyncMetadata.IsBuildingSubCoverComponentCode(
                         code) &&
                     string.IsNullOrWhiteSpace(sectionKey))
            {
                sectionKey = code[
                    ProjectCloudSyncMetadata
                        .BuildingSubCoverComponentCodePrefix.Length..];
            }
            sectionKey =
                StudioAlbumComponentIdentity.CanonicalBuildingSectionKey(
                    state.Project,
                    sectionKey);
            int provisionalOrder = StudioAlbumComponentOrderPolicy.Resolve(
                state.Project,
                identity.Code,
                identity.SourceKey,
                component.Order,
                sourceOrder);
            int order = existing?.Order ?? provisionalOrder;
            if (!merged.TryGetValue(code, out StudioCloudAlbumSection? section))
            {
                section = new StudioCloudAlbumSection
                {
                    Code = code,
                    Label = existing?.Label ?? component.Label,
                    Order = order,
                    Status = "Available",
                    OwnerEmail = identity.OwnerEmail,
                    SourceKey = identity.SourceKey,
                    ComponentKind = identity.ComponentKind,
                    SectionKey = string.IsNullOrWhiteSpace(sectionKey)
                        ? existing?.SectionKey ?? ""
                        : sectionKey,
                    SequenceKey = string.IsNullOrWhiteSpace(sequenceKey)
                        ? existing?.SequenceKey ?? ""
                        : sequenceKey,
                };
                merged.Add(code, section);
            }
            List<StudioCloudAlbumComponentPage> componentPages =
                CreateCanonicalPageDescriptors(
                    component,
                    identity,
                    sectionKey,
                    sequenceKey);
            section.PageNumbers = section.PageNumbers
                .Concat(component.PageNumbers)
                .Distinct()
                .Order()
                .ToArray();
            section.Pages = section.Pages
                .Concat(componentPages)
                .GroupBy(page => page.PageKey, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.Single())
                .OrderBy(page => page.PageNumber)
                .ToList();
            section.Order = Math.Min(section.Order, order);
            if (string.IsNullOrWhiteSpace(section.SectionKey))
                section.SectionKey = sectionKey;
            if (string.IsNullOrWhiteSpace(section.SequenceKey))
                section.SequenceKey = sequenceKey;
        }

        StudioCanonicalAlbumComponentSlotPolicy.PlaceNewComponents(
            merged.Values.OrderBy(item => item.PageNumbers.DefaultIfEmpty(int.MaxValue).Min()).ToList(),
            item => existingByCode.ContainsKey(item.Code));
        StudioUrbanLocationSubCoverOrderPolicy.Apply(merged.Values.ToList());
        List<StudioCloudAlbumSection> manifest = merged.Values
            .OrderBy(item => item.Order)
            .ThenBy(item => item.PageNumbers.FirstOrDefault())
            .ToList();
        int[] pages = manifest.SelectMany(item => item.PageNumbers).Order().ToArray();
        if (!pages.SequenceEqual(Enumerable.Range(1, build.PageCount)))
            throw new InvalidDataException("Rendered album component manifest does not cover every page exactly once.");
        foreach (StudioCloudAlbumSection component in manifest.Where(item =>
                     item.ComponentKind.Equals(
                         StudioAlbumComponentIdentity.SourceComponentKind,
                         StringComparison.OrdinalIgnoreCase) &&
                     item.Pages.Count > 0))
        {
            if (!component.Pages.Select(page => page.PageNumber)
                    .Order()
                    .SequenceEqual(component.PageNumbers))
            {
                throw new InvalidDataException(
                    $"Rendered source component '{component.Code}' has incomplete stable page metadata.");
            }
        }
        List<string> pageKeys = manifest
            .SelectMany(component => component.Pages)
            .Select(page => page.PageKey)
            .ToList();
        if (pageKeys.Distinct(StringComparer.OrdinalIgnoreCase).Count() !=
            pageKeys.Count)
        {
            throw new InvalidDataException(
                "Rendered album stable page identities must be unique.");
        }
        return manifest;
    }

    private List<StudioCloudAlbumComponentPage> CreateCanonicalPageDescriptors(
        AlbumBuildComponent component,
        AlbumComponentIdentity identity,
        string componentSectionKey,
        string componentSequenceKey)
    {
        if (!identity.ComponentKind.Equals(
                StudioAlbumComponentIdentity.SourceComponentKind,
                StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        return component.Pages.Select(page =>
        {
            string sectionKey =
                StudioAlbumComponentIdentity.CanonicalBuildingSectionKey(
                    state.Project,
                    string.IsNullOrWhiteSpace(page.SectionKey)
                        ? componentSectionKey
                        : page.SectionKey);
            string sequenceKey = string.IsNullOrWhiteSpace(page.SequenceKey)
                ? componentSequenceKey
                : page.SequenceKey.Trim();
            return new StudioCloudAlbumComponentPage
            {
                PageNumber = page.PageNumber,
                PageKey = string.IsNullOrWhiteSpace(page.PageKey)
                    ? StudioAlbumPageIdentity.Create(
                        identity.OwnerEmail,
                        identity.SourceKey,
                        page.NativeSheetId,
                        page.NativePageNumber)
                    : page.PageKey.Trim(),
                Title = (page.Title ?? "").Trim(),
                SortKey = page.SortKey,
                SectionKey = sectionKey,
                SequenceKey = sequenceKey,
            };
        }).ToList();
    }

    private AlbumComponentIdentity CanonicalAlbumComponentIdentity(
        AlbumBuildComponent component,
        string ownerEmail,
        bool hasOwnedAtd,
        bool hasVisualizations,
        IReadOnlyDictionary<string, StudioCloudAlbumSection> existingByCode)
    {
        const string sourcePrefix = "source:";
        string normalized = component.Code.Trim();
        if (ProjectCloudSyncMetadata.IsBuildingSubCoverComponentCode(normalized))
        {
            return AlbumComponentIdentity.Generated(
                StudioAlbumComponentIdentity.CanonicalComponentCode(
                    state.Project,
                    normalized));
        }
        string canonicalSectionKey =
            StudioAlbumComponentIdentity.CanonicalBuildingSectionKey(
                state.Project,
                component.SectionKey);
        // The one place that says which local material draws a generated page.
        // The gate that decides whether this account may redraw it reads the very
        // same answer - see StudioGeneratedComponentAuthority. Keeping that
        // correspondence in two places is how one of them drifts.
        StudioGeneratedComponentMaterial material =
            StudioGeneratedComponentAuthority.Resolve(
                state.Project,
                normalized,
                ownerEmail,
                hasOwnedAtd,
                hasVisualizations);
        if (material.IsHeldLocally)
        {
            return material.ComponentKind.Equals(
                    StudioAlbumComponentIdentity.SiteContextComponentKind,
                    StringComparison.OrdinalIgnoreCase)
                ? AlbumComponentIdentity.SiteContext(material.OwnerEmail, material.SourceKey)
                : AlbumComponentIdentity.Source(material.OwnerEmail, material.SourceKey);
        }
        if (normalized.Equals(
                ProjectCloudSyncMetadata.SiteContextComponentCode,
                StringComparison.OrdinalIgnoreCase))
        {
            if (existingByCode.TryGetValue(
                    ProjectCloudSyncMetadata.SiteContextComponentCode,
                    out StudioCloudAlbumSection? existingSiteContext) &&
                !string.IsNullOrWhiteSpace(existingSiteContext.SourceKey))
            {
                return AlbumComponentIdentity.SiteContext(
                    existingSiteContext.OwnerEmail,
                    existingSiteContext.SourceKey);
            }
            return AlbumComponentIdentity.Generated(normalized);
        }
        if (!normalized.StartsWith(sourcePrefix, StringComparison.OrdinalIgnoreCase))
            return AlbumComponentIdentity.Generated(normalized);
        if (StudioAlbumComponentIdentity.IsOwnedSourceCode(normalized) &&
            existingByCode.TryGetValue(normalized, out StudioCloudAlbumSection? existing))
        {
            return new AlbumComponentIdentity(
                normalized,
                existing.OwnerEmail,
                existing.SourceKey,
                StudioAlbumComponentIdentity.SourceComponentKind);
        }

        string localIdentity = !string.IsNullOrWhiteSpace(component.SourceIdentity)
            ? component.SourceIdentity.Trim()
            : StudioAlbumComponentIdentity.BaseSourceCode(normalized)[sourcePrefix.Length..].Trim();
        if (StudioAlbumComponentIdentity.TryResolveExistingSource(
                normalized,
                localIdentity,
                existingByCode.Values,
                out StudioCloudAlbumSection? existingSource) &&
            existingSource is not null)
        {
            return AlbumComponentIdentity.Source(
                existingSource.OwnerEmail,
                existingSource.SourceKey,
                canonicalSectionKey,
                component.SequenceKey);
        }

        ProjectDesignSource? source =
            StudioLegacySourceResolver.Resolve(
                state.Project,
                localIdentity);
        if (source is null)
            return AlbumComponentIdentity.Generated(normalized);
        string sourceOwner = ProjectCloudSyncMetadata.CloudOwnerEmail(source);
        return AlbumComponentIdentity.Source(
            string.IsNullOrWhiteSpace(sourceOwner) ? ownerEmail : sourceOwner,
            ProjectCloudSyncMetadata.CloudSourceKey(source),
            canonicalSectionKey,
            component.SequenceKey);
    }

    private bool TryBuildCloudUnionAlbumPreview(
        out AlbumBuildResult result,
        bool collectUi = true)
    {
        result = null!;
        if (!TryGetCachedCanonicalAlbum(out string canonicalPdfPath, out StudioCloudAlbumRevision revision))
            return false;

        if (collectUi)
            CollectUiToProject();
        if (!TryBuildCloudUnionAlbumPreview(
                canonicalPdfPath,
                revision,
                out result))
        {
            return false;
        }

        state.SaveProject();
        if (activePage == StudioPage.Albums)
            RefreshAlbumWorkspace(selectItemKey: selectedAlbumWorkspaceKey);
        RefreshSyncUi();
        return true;
    }

    private bool TryBuildCloudUnionAlbumPreview(
        string canonicalPdfPath,
        StudioCloudAlbumRevision revision,
        out AlbumBuildResult result)
    {
        result = null!;
        if (!state.HasOpenProject ||
            string.IsNullOrWhiteSpace(state.ProjectPath) ||
            !account.IsSignedIn ||
            !File.Exists(canonicalPdfPath) ||
            !HasCompleteComponentManifest(revision))
        {
            return false;
        }

        IReadOnlyList<string> rendererMigrationCodes = PrepareAlbumRendererMigration(revision);
        StudioCloudUnionPendingScope pendingScope =
            StudioCloudUnionPreviewScope.Resolve(
                state.Project,
                account.Current?.Email,
                StudioDeviceIdentity.Fingerprint,
                hasVerifiedDocumentPayload: document =>
                    StudioAuxiliarySourceLocalityPolicy.HasVerifiedPayload(
                        state.ProjectPath!,
                        document),
                hasVerifiedVisualizationPayload: image =>
                    StudioAuxiliarySourceLocalityPolicy.HasVerifiedPayload(
                        state.ProjectPath!,
                        image));
        IReadOnlyList<ProjectSourceSyncCandidate> pendingSources =
            pendingScope.Sources;
        IReadOnlyList<string> rawPendingComponents =
            pendingScope.ComponentCodes;
        string ownerEmail = CurrentCloudOwnerEmail();
        Dictionary<string, string> pendingCodeMap = rawPendingComponents
            .ToDictionary(
                code => code,
                code => CanonicalPendingComponentCode(code, ownerEmail),
                StringComparer.OrdinalIgnoreCase);
        HashSet<string> requestedCodes = pendingCodeMap.Values
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (pendingSources.Count == 0 && requestedCodes.Count == 0)
        {
            result = PointPrimaryAlbumAtCanonical(canonicalPdfPath, revision);
            return true;
        }

        string workRoot = Path.Combine(
            state.ResolveOutputFolder(),
            "cloud-local",
            "component-build");
        string workFolder = Path.Combine(workRoot, Guid.NewGuid().ToString("N"));
        try
        {
            AlbumBuildResult localBuild = BuildAlbumContributionSnapshot(workFolder);
            List<StudioCloudSourcePackage> activeServerSources = SharedCloudSources();
            List<StudioCloudAlbumSection> rendered = CreateCanonicalComponentManifest(
                localBuild,
                activeServerSources,
                revision.SectionManifest);
            List<StudioCloudAlbumSection> selected = rendered
                .Where(component =>
                    MatchesAnyPendingSource(component, pendingSources, ownerEmail) ||
                    requestedCodes.Any(code =>
                        MatchesRequestedComponentCode(component, code)))
                .ToList();
            StudioBuildingSubCoverSelection coverSelection =
                StudioBuildingSubCoverSelectionPolicy.IncludeRequiredCovers(
                    state.Project,
                    state.Album,
                    rendered,
                    selected);
            if (coverSelection.MissingRequiredCoverCodes.Count > 0)
            {
                throw new InvalidDataException(
                    "Барилгын source хуудас render хийгдсэн боловч шаардлагатай дэд нүүр үүссэнгүй: " +
                    string.Join(", ", coverSelection.MissingRequiredCoverCodes) +
                    " [reason: building_subcover_render_missing]");
            }
            selected = coverSelection.Components.ToList();
            selected = StudioFrontMatterComponentScope.IncludeCarriers(
                state.Album,
                rendered,
                selected,
                ownerEmail,
                ProjectCloudSyncAuthority.CanManageCanonicalMetadata(
                    state.Project.Cloud,
                    ownerEmail),
                requestedCodes.Contains(StudioFrontMatterComponentScope.GeneratedCode));
            string[] missing = requestedCodes
                .Where(code => selected.All(component =>
                    !MatchesRequestedComponentCode(component, code)))
                .ToArray();
            StudioMissingAlbumComponentResolution missingResolution =
                StudioAlbumComponentAcknowledgementPolicy.ResolveMissingComponents(
                    missing,
                    IsCurrentBuildingSubCover);
            string[] unrenderedSourcesWithSheets = pendingSources
                .Where(source =>
                    source.ContributesAlbumSheets &&
                    selected.All(component =>
                        !MatchesPendingSource(component, source, ownerEmail)))
                .Select(source => source.SourceKey)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (unrenderedSourcesWithSheets.Length > 0)
            {
                throw new InvalidDataException(
                    "Pending source has sheets but its album component could not be rendered locally: " +
                    string.Join(", ", unrenderedSourcesWithSheets));
            }
            // Studio's list page is not drawn once the Revit 01 carries the list (a
            // replacement), and a deferred building sub-cover is kept in the Cloud and
            // pending below - neither is a failure that must stop the sync.
            IReadOnlyList<string> unrenderedRendererMigrations =
                StudioAlbumRendererMigration.UnrenderedBlockers(
                    missing,
                    rendererMigrationCodes,
                    missingResolution.DeferredCodes,
                    code => StudioFrontMatterComponentScope.IsReplacedBySource(code, rendered));
            if (unrenderedRendererMigrations.Count > 0)
            {
                throw new InvalidDataException(
                    "A locally owned album component requires a renderer upgrade but could not be rendered. " +
                    "The existing Cloud component was preserved: " +
                    string.Join(", ", unrenderedRendererMigrations));
            }

            var patches = new List<AlbumComponentPdfPatch>();
            // Cut in one reading of the local album, not one per component.
            AlbumComponentPdfExtractor.ExtractMany(
                localBuild.OutputPath,
                selected
                    .Select((component, index) => (
                        (IEnumerable<int>)component.PageNumbers,
                        Path.Combine(workFolder, $"component-{index:D2}.pdf")))
                    .ToList());
            for (int index = 0; index < selected.Count; index++)
            {
                StudioCloudAlbumSection component = selected[index];
                string componentPdfPath = Path.Combine(workFolder, $"component-{index:D2}.pdf");
                patches.Add(new AlbumComponentPdfPatch(
                    component.Code,
                    StudioCanonicalAlbumComponentSlotPolicy.ResolveOrder(
                        state.Project,
                        component,
                        revision.SectionManifest),
                    componentPdfPath));
            }

            Dictionary<string, StudioCloudAlbumSection> currentByCode = revision.SectionManifest
                .GroupBy(component => component.Code, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => group
                        .OrderBy(component => component.Order)
                        .ThenBy(component => component.PageNumbers.FirstOrDefault())
                        .First(),
                    StringComparer.OrdinalIgnoreCase);
            AddLegacyComponentMigrationPatches(patches, selected, currentByCode);
            AddCanonicalAliasMigrationPatches(
                patches,
                selected,
                revision.SectionManifest);
            foreach (string code in missingResolution.RemovalCodes)
            {
                if (!currentByCode.TryGetValue(code, out StudioCloudAlbumSection? current))
                    continue;
                patches.Add(new AlbumComponentPdfPatch(
                    code,
                    current.Order,
                    "",
                    Remove: true));
            }
            AddStaleSourceComponentRemovalPatches(
                patches,
                selected,
                currentByCode.Values,
                pendingSources,
                ownerEmail,
                rendered);
            if (ProjectCloudSyncAuthority.CanManageCanonicalMetadata(state.Project.Cloud, ownerEmail))
                AddOrphanSubCoverRemovalPatches(patches, selected, currentByCode.Values);

            string previewFolder = Path.Combine(state.ResolveOutputFolder(), "cloud-local");
            string outputPath = Path.Combine(
                previewFolder,
                $"{SafeFileName(state.Project.PrimaryAlbum.Title)}-working-{Guid.NewGuid():N}.pdf");
            AlbumComponentPdfCompositionResult composition = AlbumComponentPdfComposer.Compose(
                canonicalPdfPath,
                revision.PageCount,
                revision.SectionManifest.Select(component => new AlbumComponentPdfSlot(
                    component.Code,
                    component.Order,
                    component.PageNumbers)).ToList(),
                patches,
                outputPath);

            CanonicalTitleBlockPreview canonicalPreview =
                PrepareCanonicalTitleBlockPreview(outputPath, composition.Components);
            outputPath = canonicalPreview.Path;
            string relativePath = ProjectWorkspacePaths.ToRelativePath(state.ProjectPath, outputPath);
            string sha256 = canonicalPreview.Sha256;
            ProjectAlbumRecord album = state.Project.PrimaryAlbum;
            album.LastPdfPath = relativePath;
            album.LastPdfSha256 = sha256;
            album.LastPageCount = canonicalPreview.PageCount;
            album.LastPageSizeSummary = revision.PageSizeSummary?.Trim() ?? "";
            lastAlbumPath = outputPath;
            state.RecordShownAlbum(
                outputPath,
                canonicalPreview.PageCount,
                album.LastPageSizeSummary,
                ownerEmail);

            result = new AlbumBuildResult
            {
                OutputPath = outputPath,
                SheetCount = localBuild.SheetCount,
                PageCount = canonicalPreview.PageCount,
            };
            result.Warnings.AddRange(localBuild.Warnings);
            if (missingResolution.DeferredCodes.Count > 0)
            {
                result.Warnings.Add(
                    "Энэ төхөөрөмж дээр render хийгдээгүй барилгын дэд нүүрийг " +
                    "Cloud хувилбараас устгалгүй, pending хэвээр хадгаллаа: " +
                    string.Join(", ", missingResolution.DeferredCodes));
            }
            Dictionary<string, StudioCloudAlbumSection> renderedByCode = rendered
                .ToDictionary(component => component.Code, StringComparer.OrdinalIgnoreCase);
            foreach (AlbumComponentPdfSlot component in composition.Components)
            {
                StudioCloudAlbumSection? source = renderedByCode.GetValueOrDefault(component.Code) ??
                    currentByCode.GetValueOrDefault(component.Code);
                result.Components.Add(new AlbumBuildComponent
                {
                    Code = component.Code,
                    Label = source?.Label ?? component.Code,
                    Order = component.Order,
                    PageNumbers = component.PageNumbers.ToList(),
                    SectionKey = source?.SectionKey ?? "",
                    SequenceKey = source?.SequenceKey ?? "",
                    Pages = source is null
                        ? []
                        : MapCloudPagesToBuildPages(
                            source,
                            component.PageNumbers),
                });
            }

            if (rendererMigrationCodes.Count > 0)
                MarkAlbumRendererCurrent();

            albumPreviewManifest.Record(result);
            CloudAlbumCacheMaintenance.Cleanup(previewFolder, outputPath);
            return true;
        }
        finally
        {
            if (ProjectWorkspacePaths.IsInside(workRoot, workFolder) && Directory.Exists(workFolder))
            {
                try
                {
                    Directory.Delete(workFolder, recursive: true);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }

    private IReadOnlyList<string> PrepareAlbumRendererMigration(
        StudioCloudAlbumRevision revision)
    {
        if (state.Project.PrimaryAlbum.RendererRevision >=
            StudioAlbumRendererMigration.CurrentRevision)
        {
            return [];
        }

        string ownerEmail = CurrentCloudOwnerEmail();
        var manifest = (revision.SectionManifest ?? [])
            .Select(component => new ProjectCloudAlbumComponentReference
            {
                Code = component.Code ?? "",
                Label = component.Label ?? "",
                Order = component.Order,
                PageNumbers = (component.PageNumbers ?? []).ToList(),
                Status = component.Status ?? "",
                OwnerEmail = component.OwnerEmail ?? "",
                SourceKey = component.SourceKey ?? "",
                ComponentKind = component.ComponentKind ?? "",
                SectionKey = component.SectionKey ?? "",
                SequenceKey = component.SequenceKey ?? "",
                Pages = (component.Pages ?? []).Select(page =>
                    new ProjectCloudAlbumComponentPageReference
                    {
                        PageNumber = page.PageNumber,
                        PageKey = page.PageKey ?? "",
                        SortKey = page.SortKey ?? "",
                        SectionKey = page.SectionKey ?? "",
                        Title = page.Title ?? "",
                        SequenceKey = page.SequenceKey ?? "",
                    }).ToList(),
            })
            .ToList();
        bool hasVisualizations = HasLocalVisualizationImages();
        IReadOnlyList<string> rawCodes =
            StudioAlbumRendererMigration.SelectLocallyRenderableComponents(
                state.Project,
                manifest,
                ownerEmail,
                HasOwnedAtdDocuments(ownerEmail),
                hasVisualizations,
                ProjectCloudSyncAuthority.CanManageCanonicalMetadata(
                    state.Project.Cloud,
                    ownerEmail));
        if (!ProjectSiteContextEditingPolicy.Resolve(state.Project, ownerEmail).CanEdit)
        {
            rawCodes = rawCodes
                .Where(code => !code.Equals(
                    ProjectCloudSyncMetadata.SiteContextComponentCode,
                    StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        if (rawCodes.Count == 0)
        {
            MarkAlbumRendererCurrent();
            return [];
        }

        ProjectCloudSyncMetadata.MarkAlbumComponentsPending(state.Project, rawCodes);
        return rawCodes
            .Select(code => CanonicalPendingComponentCode(code, ownerEmail))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Draws the album's pages again from source.
    ///
    /// The cloud union preview composes from the canonical album's own pages, so
    /// a page rendered by an older build survives every ordinary refresh - the
    /// only way it leaves the album is for the device that owns it to render it
    /// again. This marks those components and takes the local build path, which
    /// the union preview otherwise short-circuits.
    /// </summary>
    private void RebuildAlbumFromSource()
    {
        if (!state.HasOpenProject || !CanEditProjectContent())
            return;

        int codes = MarkOwnAlbumComponentsForRerender();
        bool rebuilt = UpdateAlbum(
            silent: false,
            statusPrefix: "Альбом эх үүсвэрээс бүрэн дахин байгуулагдлаа",
            origin: StudioWorkspaceOperation.CloudSync);
        if (!rebuilt)
            return;

        SetStatus(codes == 0
            ? "Альбом дахин байгуулагдлаа."
            : $"Альбом дахин байгуулагдаж, {codes} хэсэг Sync-ээр солигдохоор бэлдлээ.");
    }

    /// <summary>
    /// Re-arms the source components the cloud album has filed under the wrong
    /// building, so the next Sync carries the correction the person already made.
    ///
    /// Returns how many sources were newly armed - zero while there is nothing
    /// to correct AND zero once they are already waiting, because this runs
    /// every time the album is shown and a message on every visit teaches people
    /// to ignore it.
    /// </summary>
    private int ArmStaleCloudBuildingComponents()
    {
        if (!state.HasOpenProject)
            return 0;

        IReadOnlyList<string> stale =
            StudioBuildingCompositionResliceScope.StaleCloudSourceComponentCodes(
                state.Project,
                state.Album,
                CurrentCloudOwnerEmail());
        if (stale.Count == 0)
            return 0;

        HashSet<string> before = ProjectCloudSyncMetadata
            .PendingAlbumComponents(state.Project)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        string[] added = stale
            .Where(code => !before.Contains(code))
            .ToArray();
        if (added.Length == 0)
            return 0;

        ProjectCloudSyncMetadata.MarkAlbumComponentsPending(state.Project, added);
        state.SaveProject();
        return added.Length;
    }

    /// <summary>
    /// Marks the components this device can draw itself, so a rebuild reaches
    /// the shared album rather than only the local copy. Returns how many.
    /// </summary>
    private int MarkOwnAlbumComponentsForRerender()
    {
        string ownerEmail = CurrentCloudOwnerEmail();
        IReadOnlyList<string> codes =
            StudioAlbumRendererMigration.SelectLocallyRenderableComponents(
                state.Project,
                state.Project.Cloud.SharedAlbumComponents ?? [],
                ownerEmail,
                HasOwnedAtdDocuments(ownerEmail),
                HasLocalVisualizationImages(),
                ProjectCloudSyncAuthority.CanManageCanonicalMetadata(
                    state.Project.Cloud,
                    ownerEmail));
        if (codes.Count == 0)
            return 0;

        ProjectCloudSyncMetadata.MarkAlbumComponentsPending(state.Project, codes);
        MarkAlbumRendererCurrent();
        state.SaveProject();
        return codes.Count;
    }

    /// <summary>
    /// Whether the album's pages were drawn by a build older than the current
    /// renderer. Those pages must be drawn again; composing the canonical album
    /// would put them straight back.
    /// </summary>
    private bool AlbumWasRenderedByAnOlderBuild() =>
        state.HasOpenProject &&
        state.Project.PrimaryAlbum.RendererRevision <
            StudioAlbumRendererMigration.CurrentRevision;

    private void MarkAlbumRendererCurrent()
    {
        state.Project.PrimaryAlbum.RendererRevision =
            StudioAlbumRendererMigration.CurrentRevision;
    }

    private bool TryGetCachedCanonicalAlbum(
        out string canonicalPdfPath,
        out StudioCloudAlbumRevision revision)
    {
        canonicalPdfPath = ResolveLastReceivedCloudAlbumPath() ?? "";
        ProjectCloudLink cloud = state.Project.Cloud;
        List<StudioCloudAlbumSection> components = (cloud.SharedAlbumComponents ?? [])
            .Where(component => !string.IsNullOrWhiteSpace(component.Code))
            .Select(component => new StudioCloudAlbumSection
            {
                Code = component.Code,
                Label = component.Label,
                Order = component.Order,
                PageNumbers = (component.PageNumbers ?? []).ToArray(),
                Status = component.Status,
                OwnerEmail = component.OwnerEmail,
                SourceKey = component.SourceKey,
                ComponentKind = component.ComponentKind,
                SectionKey = component.SectionKey,
                SequenceKey = component.SequenceKey,
                Pages = (component.Pages ?? []).Select(page =>
                    new StudioCloudAlbumComponentPage
                    {
                        PageNumber = page.PageNumber,
                        PageKey = page.PageKey,
                        SortKey = page.SortKey,
                        SectionKey = page.SectionKey,
                        Title = page.Title,
                        SequenceKey = page.SequenceKey,
                    }).ToList(),
            })
            .ToList();
        int pageCount = components
            .SelectMany(component => component.PageNumbers)
            .DefaultIfEmpty(0)
            .Max();
        revision = new StudioCloudAlbumRevision
        {
            RevisionId = cloud.LastReceivedAlbumRevisionId,
            RevisionNumber = cloud.LastReceivedAlbumRevisionNumber,
            PdfSha256 = cloud.LastReceivedAlbumSha256,
            PageCount = pageCount,
            PageSizeSummary = state.Project.PrimaryAlbum.LastPageSizeSummary,
            SectionManifest = components,
        };
        bool hasVerifiedServerRevision =
            !string.IsNullOrWhiteSpace(canonicalPdfPath) &&
            File.Exists(canonicalPdfPath) &&
            HasCompleteComponentManifest(revision);
        StudioCanonicalAlbumPreviewDecision previewDecision =
            StudioCanonicalAlbumPreviewPolicy.Resolve(
                StudioCanonicalAlbumRebuildPolicy.ResolvePersisted(state.Project),
                hasVerifiedServerRevision);
        if (!previewDecision.CanDisplay)
        {
            return false;
        }

        // The verified server PDF and its manifest are the canonical physical
        // order. A device must never rewrite that order from local project
        // state while opening the cached revision.
        return true;
    }

    private List<StudioCloudSourcePackage> SharedCloudSources() =>
        StudioSharedSourceProjection
            .Create(state.Project.Cloud.SharedSources ?? [])
            .ToList();

    private AlbumBuildResult PointPrimaryAlbumAtCanonical(
        string canonicalPdfPath,
        StudioCloudAlbumRevision revision)
    {
        List<AlbumComponentPdfSlot> components = revision.SectionManifest
            .Select(component => new AlbumComponentPdfSlot(
                component.Code,
                component.Order,
                component.PageNumbers))
            .ToList();
        CanonicalTitleBlockPreview canonicalPreview =
            PrepareCanonicalTitleBlockPreview(canonicalPdfPath, components);
        string previewPath = canonicalPreview.Path;
        string relativePath = ProjectWorkspacePaths.ToRelativePath(
            state.ProjectPath!,
            previewPath);
        ProjectAlbumRecord album = state.Project.PrimaryAlbum;
        album.LastPdfPath = relativePath;
        album.LastPdfSha256 = canonicalPreview.Sha256;
        album.LastPageCount = canonicalPreview.PageCount;
        album.LastPageSizeSummary = revision.PageSizeSummary?.Trim() ?? "";
        lastAlbumPath = previewPath;
        state.RecordShownAlbum(
            previewPath,
            canonicalPreview.PageCount,
            album.LastPageSizeSummary,
            CurrentCloudOwnerEmail());
        var result = new AlbumBuildResult
        {
            OutputPath = previewPath,
            SheetCount = state.Library.Snapshot().Count,
            PageCount = canonicalPreview.PageCount,
        };
        result.Components.AddRange(revision.SectionManifest.Select(component => new AlbumBuildComponent
        {
            Code = component.Code,
            Label = component.Label,
            Order = component.Order,
            PageNumbers = component.PageNumbers.ToList(),
            SectionKey = component.SectionKey,
            SequenceKey = component.SequenceKey,
            Pages = MapCloudPagesToBuildPages(
                component,
                component.PageNumbers),
        }));
        albumPreviewManifest.Record(result);
        return result;
    }

    private static List<AlbumBuildComponentPage> MapCloudPagesToBuildPages(
        StudioCloudAlbumSection component,
        IReadOnlyList<int> targetPageNumbers)
    {
        IReadOnlyList<StudioCloudAlbumComponentPage> sourcePages =
            (component.Pages ?? [])
            .OrderBy(page => page.PageNumber)
            .ToArray();
        int[] targets = (targetPageNumbers ?? [])
            .Distinct()
            .Order()
            .ToArray();
        if (sourcePages.Count == 0)
            return [];
        if (sourcePages.Count != targets.Length)
        {
            throw new InvalidDataException(
                $"Canonical component '{component.Code}' page metadata does not match its physical pages.");
        }

        return sourcePages.Select((page, index) =>
            new AlbumBuildComponentPage
            {
                PageNumber = targets[index],
                PageKey = page.PageKey,
                SortKey = page.SortKey,
                SectionKey = page.SectionKey,
                Title = page.Title,
                SequenceKey = page.SequenceKey,
            }).ToList();
    }

    private CanonicalTitleBlockPreview PrepareCanonicalTitleBlockPreview(
        string inputPdfPath,
        IReadOnlyList<AlbumComponentPdfSlot> components)
    {
        AlbumProject canonicalProject = state.CreateAlbumBuildProject(
            reconcileLinkedProjectAssets: false);
        string inputSha256 = ComputeFileSha256(inputPdfPath);
        string signature =
            PdfSharpAlbumWriter.ComputeCanonicalTitleBlockSignature(canonicalProject);
        string cacheFolder = Path.Combine(
            state.ResolveOutputFolder(),
            "cloud-local",
            "titleblock");
        Directory.CreateDirectory(cacheFolder);
        // The shown copy carries the signed-in person's own signature beside
        // their name; its key keeps a copy signed with an older one from being
        // served. The shared album itself is never signed here.
        IReadOnlyList<TitleBlockSignature> holderSignatures = CurrentTitleBlockSignatures();
        string outputPath = Path.Combine(
            cacheFolder,
            $"canonical-{inputSha256[..16]}{SignatureStampSuffix(holderSignatures)}-{signature[..16]}.pdf");
        if (!File.Exists(outputPath))
        {
            string temporaryPath = outputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string signedPath = temporaryPath + ".signed";
            try
            {
                PdfSharpAlbumWriter.RestampCanonicalTitleBlocks(
                    inputPdfPath,
                    canonicalProject,
                    components,
                    temporaryPath);
                if (holderSignatures.Count > 0)
                {
                    TitleBlockSignatureStamper.Stamp(temporaryPath, signedPath, holderSignatures);
                    File.Move(signedPath, outputPath, overwrite: true);
                }
                else
                {
                    File.Move(temporaryPath, outputPath, overwrite: true);
                }
            }
            finally
            {
                TryDeleteSignatureTemp(signedPath);
                if (File.Exists(temporaryPath))
                {
                    try
                    {
                        File.Delete(temporaryPath);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
            }
        }

        int pageCount;
        using (var document = PdfSharp.Pdf.IO.PdfReader.Open(
                   outputPath,
                   PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
        {
            pageCount = document.PageCount;
        }
        string outputSha256 = ComputeFileSha256(outputPath);
        CloudAlbumCacheMaintenance.Cleanup(cacheFolder, outputPath);
        return new CanonicalTitleBlockPreview(
            outputPath,
            outputSha256,
            signature,
            pageCount);
    }

    private async Task<CanonicalTitleBlockPublicationOutcome>
        PublishCanonicalTitleBlockRevisionAsync(
            string projectId,
            string albumId,
            StudioCloudAlbumRevision startingRevision)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectId);
        ArgumentException.ThrowIfNullOrWhiteSpace(albumId);
        ArgumentNullException.ThrowIfNull(startingRevision);

        string root = Path.Combine(
            state.ResolveOutputFolder(),
            "cloud",
            "titleblock-publish");
        string workFolder = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workFolder);
        StudioCloudAlbumRevision candidate = startingRevision;
        try
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                StudioCloudProjectDetail canonical =
                    await account.GetProjectAsync(projectId);
                state.LinkCurrentProjectToCloud(
                    canonical,
                    account.Current!.ServerUrl,
                    account.Current.Email,
                    preserveCreation: true,
                    preserveSyncState: true);
                await ApplyCloudProjectRenderProfileAsync(canonical);

                IReadOnlyList<StudioCloudAlbum> albums =
                    await account.ListAlbumsAsync(projectId);
                StudioCloudAlbum album = albums.FirstOrDefault(item =>
                        item.AlbumId.Equals(albumId, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException(
                        "Canonical Cloud album disappeared while its title block was being updated.");
                candidate = CurrentCloudAlbumRevision(album)
                    ?? throw new InvalidDataException(
                        "Canonical Cloud album has no current revision.");
                if (!HasCompleteComponentManifest(candidate))
                {
                    throw new InvalidDataException(
                        "Canonical Cloud album has no complete component manifest. " +
                        "Its shared pages cannot be restamped safely.");
                }

                AlbumProject canonicalProject = state.CreateAlbumBuildProject(
                    reconcileLinkedProjectAssets: false);
                string signature =
                    PdfSharpAlbumWriter.ComputeCanonicalTitleBlockSignature(
                        canonicalProject);
                string inputPath = Path.Combine(
                    workFolder,
                    $"canonical-r{candidate.RevisionNumber:D4}-{attempt}.pdf");
                await account.DownloadAlbumRevisionPdfAsync(candidate, inputPath);
                string downloadedHash = ComputeFileSha256(inputPath);
                if (!string.IsNullOrWhiteSpace(candidate.PdfSha256) &&
                    !downloadedHash.Equals(
                        candidate.PdfSha256,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        "Downloaded canonical album hash did not match the current Cloud revision.");
                }

                if (PdfSharpAlbumWriter.HasCanonicalTitleBlockSignature(
                        inputPath,
                        signature))
                {
                    return new CanonicalTitleBlockPublicationOutcome(
                        candidate,
                        signature,
                        Uploaded: false);
                }

                string outputPath = Path.Combine(
                    workFolder,
                    $"canonical-titleblock-{attempt}.pdf");
                List<AlbumComponentPdfSlot> components = candidate.SectionManifest
                    .Select(component => new AlbumComponentPdfSlot(
                        component.Code,
                        component.Order,
                        component.PageNumbers))
                    .ToList();
                PdfSharpAlbumWriter.RestampCanonicalTitleBlocks(
                    inputPath,
                    canonicalProject,
                    components,
                    outputPath);

                // Recheck both metadata and album revision immediately before
                // upload. A collaborator may have merged another component
                // while this device was repainting the canonical cells.
                StudioCloudProjectDetail gate =
                    await account.GetProjectAsync(projectId);
                IReadOnlyList<StudioCloudAlbum> gateAlbums =
                    await account.ListAlbumsAsync(projectId);
                StudioCloudAlbum? gateAlbum = gateAlbums.FirstOrDefault(item =>
                    item.AlbumId.Equals(albumId, StringComparison.OrdinalIgnoreCase));
                StudioCloudAlbumRevision? gateRevision =
                    gateAlbum is null ? null : CurrentCloudAlbumRevision(gateAlbum);
                if (gateRevision is null ||
                    !gateRevision.RevisionId.Equals(
                        candidate.RevisionId,
                        StringComparison.OrdinalIgnoreCase) ||
                    !gate.Project.ConcurrencyToken.Equals(
                        canonical.Project.ConcurrencyToken,
                        StringComparison.Ordinal))
                {
                    continue;
                }

                StudioCloudAlbumRevision uploaded;
                try
                {
                    // The base revision check and manifest inheritance happen
                    // inside revision creation, so no manifestless revision is
                    // exposed between two requests.
                    uploaded = await account.UploadAlbumRevisionAsync(
                        projectId,
                        albumId,
                        outputPath,
                        candidate.PageCount,
                        candidate.PageSizeSummary,
                        gate.Project.ConcurrencyToken,
                        expectedBaseRevisionId: candidate.RevisionId,
                        inheritComponentManifest: true);
                }
                catch (StudioAccountException exception) when (
                    exception.StatusCode is System.Net.HttpStatusCode.Conflict or
                        System.Net.HttpStatusCode.PreconditionFailed)
                {
                    continue;
                }

                IReadOnlyList<StudioCloudAlbum> confirmedAlbums =
                    await account.ListAlbumsAsync(projectId);
                StudioCloudAlbum? confirmedAlbum = confirmedAlbums.FirstOrDefault(item =>
                    item.AlbumId.Equals(albumId, StringComparison.OrdinalIgnoreCase));
                StudioCloudAlbumRevision? confirmed = confirmedAlbum is null
                    ? null
                    : CurrentCloudAlbumRevision(confirmedAlbum);
                if (confirmed is not null &&
                    confirmed.RevisionId.Equals(
                        uploaded.RevisionId,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return new CanonicalTitleBlockPublicationOutcome(
                        uploaded,
                        signature,
                        Uploaded: true);
                }
            }

            throw new InvalidOperationException(
                "Cloud album changed repeatedly while its canonical title block was being updated. " +
                "No collaborator page was overwritten; run Sync again.");
        }
        finally
        {
            if (ProjectWorkspacePaths.IsInside(root, workFolder) &&
                Directory.Exists(workFolder))
            {
                try
                {
                    Directory.Delete(workFolder, recursive: true);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }

    private void AddLegacyComponentMigrationPatches(
        ICollection<AlbumComponentPdfPatch> patches,
        IReadOnlyList<StudioCloudAlbumSection> selected,
        IReadOnlyDictionary<string, StudioCloudAlbumSection> currentByCode)
    {
        foreach (StudioCloudAlbumSection component in selected.Where(item =>
                     item.ComponentKind.Equals(
                         StudioAlbumComponentIdentity.SourceComponentKind,
                         StringComparison.OrdinalIgnoreCase)))
        {
            string legacyCode = component.SourceKey switch
            {
                StudioAlbumComponentIdentity.AtdSourceKey => ProjectCloudSyncMetadata.ApprovedAtdComponentCode,
                StudioAlbumComponentIdentity.VisualizationSourceKey => ProjectCloudSyncMetadata.VisualizationsComponentCode,
                _ => "source:" + component.SourceKey,
            };
            if (!currentByCode.TryGetValue(legacyCode, out StudioCloudAlbumSection? legacy) ||
                patches.Any(item => item.Code.Equals(legacyCode, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            if (!component.SourceKey.Equals(
                    StudioAlbumComponentIdentity.AtdSourceKey,
                    StringComparison.OrdinalIgnoreCase) &&
                !component.SourceKey.Equals(
                    StudioAlbumComponentIdentity.VisualizationSourceKey,
                    StringComparison.OrdinalIgnoreCase) &&
                !StudioLegacySourceResolver.CanRetireUnqualifiedComponent(
                    state.Project,
                    component.SourceKey,
                    component.OwnerEmail))
            {
                // source:<SourceKey> did not encode an immutable owner.
                // Preserve it when more than one contributor can own the key.
                continue;
            }
            patches.Add(new AlbumComponentPdfPatch(
                legacy.Code,
                legacy.Order,
                "",
                Remove: true));
        }
    }

    /// <summary>
    /// Хуудасгүй болсон бүлгийн дэд нүүр (бүлгийн нэр солигдсон, эх үүсвэрийн бүх хуудас өөр бүлэгт шилжсэн — Мань эр 2026-12-09:
    /// «давхардсан буруу нэртэй дэд нүүрнүүд байгаад байна») canonical альбумаас хасагдана: дэд нүүр зөвхөн тэр бүлгийн эх үүсвэрийн хуудастай
    /// үед л альбумд байна.
    /// </summary>
    private static void AddOrphanSubCoverRemovalPatches(
        ICollection<AlbumComponentPdfPatch> patches,
        IReadOnlyList<StudioCloudAlbumSection> selected,
        IEnumerable<StudioCloudAlbumSection> current)
    {
        var removed = new HashSet<string>(
            patches.Where(p => p.Remove).Select(p => p.Code),
            StringComparer.OrdinalIgnoreCase);
        List<StudioCloudAlbumSection> after = selected
            .Concat(current.Where(c => selected.All(s => !s.Code.Equals(c.Code, StringComparison.OrdinalIgnoreCase))))
            .Where(c => !removed.Contains(c.Code))
            .ToList();
        static string SectionOf(StudioCloudAlbumSection c) =>
            !string.IsNullOrWhiteSpace(c.SectionKey)
                ? c.SectionKey.Trim()
                : ProjectCloudSyncMetadata.IsBuildingSubCoverComponentCode(c.Code)
                    ? c.Code[ProjectCloudSyncMetadata.BuildingSubCoverComponentCodePrefix.Length..].Trim()
                    : "";
        var sectionsWithPages = new HashSet<string>(
            after.Where(c => c.Code.StartsWith("source:", StringComparison.OrdinalIgnoreCase) &&
                             ((c.PageNumbers?.Length ?? 0) > 0 || (c.Pages?.Count ?? 0) > 0))
                .SelectMany(c => new[] { SectionOf(c) }.Concat((c.Pages ?? []).Select(p => (p.SectionKey ?? "").Trim())))
                .Where(k => k.Length > 0),
            StringComparer.OrdinalIgnoreCase);
        foreach (StudioCloudAlbumSection cover in OrphanSubCovers(current, removed, sectionsWithPages, SectionOf))
        {
            foreach (AlbumComponentPdfPatch stale in patches.Where(p => p.Code.Equals(cover.Code, StringComparison.OrdinalIgnoreCase)).ToList())
                patches.Remove(stale);
            patches.Add(new AlbumComponentPdfPatch(cover.Code, cover.Order, "", Remove: true));
            removed.Add(cover.Code);
        }
    }

    private static List<StudioCloudAlbumSection> OrphanSubCovers(
        IEnumerable<StudioCloudAlbumSection> current,
        IReadOnlySet<string> removed,
        IReadOnlySet<string> sectionsWithPages,
        Func<StudioCloudAlbumSection, string> sectionOf)
    {
        var found = new List<StudioCloudAlbumSection>();
        foreach (StudioCloudAlbumSection cover in current.Where(c => ProjectCloudSyncMetadata.IsBuildingSubCoverComponentCode(c.Code)))
        {
            string section = sectionOf(cover);
            if (section.Length == 0 || sectionsWithPages.Contains(section) || removed.Contains(cover.Code)) continue;
            // Барилгын (studio-building:) дэд нүүр барилгын иж бүрдлээр удирдагдана — зөвхөн эх үүсвэрийн бүлгийн (category:) дэд нүүр.
            if (!section.StartsWith("category:", StringComparison.OrdinalIgnoreCase)) continue;
            found.Add(cover);
        }
        return found;
    }

    /// <summary>Хуудасгүй болсон бүлгийн дэд нүүрийг Cloud-оос хасах илгээлт (локал угсралтын patch-тай ижил дүрмээр).</summary>
    private static void AddOrphanSubCoverRemovalUploads(
        List<StudioAlbumComponentUpload> uploads,
        IReadOnlyList<StudioCloudAlbumSection> selected,
        IEnumerable<StudioCloudAlbumSection> current,
        IReadOnlyList<StudioCloudAlbumSection> rendered)
    {
        var patches = new List<AlbumComponentPdfPatch>();
        foreach (StudioAlbumComponentUpload u in uploads.Where(u => u.Remove))
            patches.Add(new AlbumComponentPdfPatch(u.Code, u.Order, "", Remove: true));
        List<StudioCloudAlbumSection> currentList = current.ToList();
        AddOrphanSubCoverRemovalPatches(patches, selected, currentList);
        foreach (AlbumComponentPdfPatch p in patches.Where(p => p.Remove))
        {
            if (uploads.Any(u => u.Code.Equals(p.Code, StringComparison.OrdinalIgnoreCase))) continue;
            if (rendered.Any(r => r.Code.Equals(p.Code, StringComparison.OrdinalIgnoreCase))) continue;
            StudioCloudAlbumSection cover = currentList.First(c => c.Code.Equals(p.Code, StringComparison.OrdinalIgnoreCase));
            uploads.Add(new StudioAlbumComponentUpload(cover.Code, cover.Label, cover.Order, "", Remove: true,
                SourceKey: cover.SourceKey, ComponentKind: cover.ComponentKind, SectionKey: cover.SectionKey, SequenceKey: cover.SequenceKey));
        }
    }

    private void AddCanonicalAliasMigrationPatches(
        ICollection<AlbumComponentPdfPatch> patches,
        IReadOnlyList<StudioCloudAlbumSection> selected,
        IEnumerable<StudioCloudAlbumSection> current)
    {
        HashSet<string> selectedCodes = selected
            .Select(component => component.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (StudioCloudAlbumSection component in current)
        {
            string canonicalCode = StudioAlbumComponentIdentity.CanonicalComponentCode(
                state.Project,
                component.Code);
            if (canonicalCode.Equals(component.Code, StringComparison.OrdinalIgnoreCase) ||
                !selectedCodes.Contains(canonicalCode) ||
                patches.Any(patch => patch.Code.Equals(
                    component.Code,
                    StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            patches.Add(new AlbumComponentPdfPatch(
                component.Code,
                component.Order,
                "",
                Remove: true));
        }
    }

    private async Task<AlbumComponentMergeOutcome> MergePendingAlbumComponentsAsync(
        string projectId,
        StudioCloudAlbum serverAlbum,
        StudioCloudAlbumRevision currentRevision,
        string projectConcurrencyToken,
        IReadOnlyList<ProjectSourceSyncCandidate> pendingSources,
        IReadOnlyList<string> rawPendingComponents,
        IReadOnlyList<StudioCloudSourcePackage> activeServerSources,
        IReadOnlyList<string> rendererMigrationCodes)
    {
        if (!HasCompleteComponentManifest(currentRevision))
        {
            throw new InvalidOperationException(
                "The current Cloud album has no complete component manifest. " +
                "A device with the complete album must Sync once before collaborators can add components.");
        }

        string ownerEmail = CurrentCloudOwnerEmail();
        Dictionary<string, string> pendingCodeMap = rawPendingComponents
            .ToDictionary(
                code => code,
                code => CanonicalPendingComponentCode(code, ownerEmail),
                StringComparer.OrdinalIgnoreCase);
        HashSet<string> requestedCodes = pendingCodeMap.Values
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (pendingSources.Count == 0 && requestedCodes.Count == 0)
        {
            StudioCloudAlbumRevision? reflowed =
                await StudioCanonicalAlbumReflowPolicy.RequestIfRequiredAsync(
                    serverAlbum,
                    uploads => account.MergeAlbumComponentsAsync(
                        projectId,
                        serverAlbum.AlbumId,
                        currentRevision.RevisionId,
                        projectConcurrencyToken,
                        uploads));
            return new AlbumComponentMergeOutcome(
                reflowed ?? currentRevision,
                0,
                [],
                []);
        }

        string root = Path.Combine(state.ResolveOutputFolder(), "cloud", "component-sync");
        string workFolder = Path.Combine(root, Guid.NewGuid().ToString("N"));
        try
        {
            AlbumBuildResult build = BuildAlbumContributionSnapshot(workFolder);
            List<StudioCloudAlbumSection> rendered = CreateCanonicalComponentManifest(
                build,
                activeServerSources,
                currentRevision.SectionManifest);
            List<StudioCloudAlbumSection> selected = rendered
                .Where(component =>
                    MatchesAnyPendingSource(component, pendingSources, ownerEmail) ||
                    requestedCodes.Any(code =>
                        MatchesRequestedComponentCode(component, code)))
                .ToList();
            StudioBuildingSubCoverSelection coverSelection =
                StudioBuildingSubCoverSelectionPolicy.IncludeRequiredCovers(
                    state.Project,
                    state.Album,
                    rendered,
                    selected);
            if (coverSelection.MissingRequiredCoverCodes.Count > 0)
            {
                throw new InvalidDataException(
                    "Барилгын source хуудас render хийгдсэн боловч шаардлагатай дэд нүүр үүссэнгүй: " +
                    string.Join(", ", coverSelection.MissingRequiredCoverCodes) +
                    " [reason: building_subcover_render_missing]");
            }
            selected = coverSelection.Components.ToList();
            selected = StudioFrontMatterComponentScope.IncludeCarriers(
                state.Album,
                rendered,
                selected,
                ownerEmail,
                ProjectCloudSyncAuthority.CanManageCanonicalMetadata(
                    state.Project.Cloud,
                    ownerEmail),
                requestedCodes.Contains(StudioFrontMatterComponentScope.GeneratedCode));
            string[] missing = requestedCodes
                .Where(code => selected.All(component =>
                    !MatchesRequestedComponentCode(component, code)))
                .ToArray();
            StudioMissingAlbumComponentResolution missingResolution =
                StudioAlbumComponentAcknowledgementPolicy.ResolveMissingComponents(
                    missing,
                    IsCurrentBuildingSubCover);
            string[] unrenderedSourcesWithSheets = pendingSources
                .Where(source =>
                    source.ContributesAlbumSheets &&
                    selected.All(component =>
                        !MatchesPendingSource(component, source, ownerEmail)))
                .Select(source => source.SourceKey)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (unrenderedSourcesWithSheets.Length > 0)
            {
                throw new InvalidDataException(
                    "Pending source has sheets but its album component could not be rendered locally: " +
                    string.Join(", ", unrenderedSourcesWithSheets));
            }
            // Studio's list page is not drawn once the Revit 01 carries the list (a
            // replacement), and a deferred building sub-cover is kept in the Cloud and
            // pending below - neither is a failure that must stop the sync.
            IReadOnlyList<string> unrenderedRendererMigrations =
                StudioAlbumRendererMigration.UnrenderedBlockers(
                    missing,
                    rendererMigrationCodes,
                    missingResolution.DeferredCodes,
                    code => StudioFrontMatterComponentScope.IsReplacedBySource(code, rendered));
            if (unrenderedRendererMigrations.Count > 0)
            {
                throw new InvalidDataException(
                    "A locally owned album component requires a renderer upgrade but could not be rendered. " +
                    "The existing Cloud component was preserved: " +
                    string.Join(", ", unrenderedRendererMigrations));
            }

            var uploads = new List<StudioAlbumComponentUpload>();
            AlbumComponentPdfExtractor.ExtractMany(
                build.OutputPath,
                selected
                    .Select((component, index) => (
                        (IEnumerable<int>)component.PageNumbers,
                        Path.Combine(workFolder, $"component-{index:D2}.pdf")))
                    .ToList());
            for (int index = 0; index < selected.Count; index++)
            {
                StudioCloudAlbumSection component = selected[index];
                string outputPath = Path.Combine(workFolder, $"component-{index:D2}.pdf");
                uploads.Add(new StudioAlbumComponentUpload(
                    component.Code,
                    component.Label,
                    component.Order,
                    outputPath,
                    SourceKey: component.SourceKey,
                    ComponentKind: component.ComponentKind,
                    SectionKey: component.SectionKey,
                    SequenceKey: component.SequenceKey,
                    Pages: RebaseComponentPages(component)));
            }

            Dictionary<string, StudioCloudAlbumSection> currentByCode = currentRevision.SectionManifest
                .GroupBy(component => component.Code, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => group
                        .OrderBy(component => component.Order)
                        .ThenBy(component => component.PageNumbers.FirstOrDefault())
                        .First(),
                    StringComparer.OrdinalIgnoreCase);
            AddLegacyComponentMigrationRemovals(uploads, selected, currentByCode);
            AddCanonicalAliasMigrationRemovals(
                uploads,
                selected,
                currentRevision.SectionManifest);
            foreach (string code in missingResolution.RemovalCodes)
            {
                if (!currentByCode.TryGetValue(code, out StudioCloudAlbumSection? current))
                    continue;
                uploads.Add(new StudioAlbumComponentUpload(
                    code,
                    current.Label,
                    current.Order,
                    "",
                    Remove: true,
                    SourceKey: current.SourceKey,
                    ComponentKind: current.ComponentKind,
                    SectionKey: current.SectionKey,
                    SequenceKey: current.SequenceKey));
            }
            foreach (StudioCloudAlbumSection current in
                     StudioAlbumComponentRemovalPlanner.FindMissingSourceComponents(
                         currentByCode.Values,
                         missingResolution.RemovalCodes))
            {
                if (uploads.Any(upload => upload.Code.Equals(
                        current.Code,
                        StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                uploads.Add(new StudioAlbumComponentUpload(
                    current.Code,
                    current.Label,
                    current.Order,
                    "",
                    Remove: true,
                    SourceKey: current.SourceKey,
                    ComponentKind: current.ComponentKind,
                    SectionKey: current.SectionKey,
                    SequenceKey: current.SequenceKey));
            }
            AddStaleSourceComponentRemovalUploads(
                uploads,
                selected,
                currentByCode.Values,
                pendingSources,
                ownerEmail,
                rendered);
            if (ProjectCloudSyncAuthority.CanManageCanonicalMetadata(state.Project.Cloud, ownerEmail))
                AddOrphanSubCoverRemovalUploads(uploads, selected, currentByCode.Values, rendered);
            StudioComponentRemovalGuard.Require(uploads, rendered);
            StudioCanonicalAlbumRebuildResolution canonicalRebuild =
                StudioCanonicalAlbumRebuildPolicy.ResolvePersisted(
                    state.Project);
            uploads = StudioCanonicalAlbumRebuildPolicy.ApplyTombstoneUploads(
                    canonicalRebuild,
                    currentRevision.SectionManifest,
                    uploads)
                .ToList();

            StudioCloudAlbumRevision merged =
                uploads.Count == 0 && !serverAlbum.CanonicalReflowRequired
                ? currentRevision
                : await account.MergeAlbumComponentsAsync(
                    projectId,
                    serverAlbum.AlbumId,
                    currentRevision.RevisionId,
                    projectConcurrencyToken,
                    uploads);
            if (!ReferenceEquals(merged, currentRevision))
            {
                // Мастер, 2026-10-31: which components a device sent was nowhere in its log, so
                // R64's placeholder company pages could not be traced to the Studio that sent them.
                RecordDiagnosticOperation(
                    StudioOperationDiagnosticLog.CreateOperationId(),
                    "cloud_album_component_merge",
                    "completed",
                    "component_merge_sent",
                    $"R{currentRevision.RevisionNumber} → R{merged.RevisionNumber} ({merged.PageCount} хуудас): " +
                    string.Join(", ", uploads.Select(upload => (upload.Remove ? "−" : "") + upload.Code)));
                AdoptLocalMerge(serverAlbum, currentRevision, merged, uploads, ownerEmail);
            }
            IReadOnlyList<string> confirmedPendingCodes =
                StudioAlbumComponentAcknowledgementPolicy.ConfirmedPendingCodes(
                    pendingCodeMap,
                    merged.SectionManifest,
                    uploads,
                    missingResolution.DeferredCodes,
                    missingResolution.RemovalCodes,
                    component => StudioSubCoverServerState.IsCurrent(state.Project, component));
            return new AlbumComponentMergeOutcome(
                merged,
                uploads.Count,
                confirmedPendingCodes,
                missingResolution.DeferredCodes);
        }
        finally
        {
            if (ProjectWorkspacePaths.IsInside(root, workFolder) && Directory.Exists(workFolder))
            {
                try
                {
                    Directory.Delete(workFolder, recursive: true);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }

    private async Task<StudioCloudAlbumRevision?> TryBootstrapAlbumComponentManifestAsync(
        string projectId,
        StudioCloudAlbum serverAlbum,
        StudioCloudAlbumRevision currentRevision,
        IReadOnlyList<StudioCloudSourcePackage> activeServerSources)
    {
        if (HasCompleteComponentManifest(currentRevision))
            return currentRevision;

        if (StudioAlbumComponentIdentity.HasNoAssignedPages(
                currentRevision.SectionManifest) &&
            currentRevision.PageCount > 0)
        {
            return await account.SetAlbumComponentManifestAsync(
                projectId,
                serverAlbum.AlbumId,
                currentRevision.RevisionId,
                state.Project.Cloud.ServerSnapshot.ConcurrencyToken,
                currentRevision.RevisionId,
                [
                    StudioAlbumComponentIdentity.CreateLegacySnapshotSection(
                        currentRevision.PageCount),
                ]);
        }

        string root = Path.Combine(state.ResolveOutputFolder(), "cloud", "component-bootstrap");
        string workFolder = Path.Combine(root, Guid.NewGuid().ToString("N"));
        try
        {
            AlbumBuildResult build = BuildAlbumContributionSnapshot(workFolder);
            string renderedHash = ComputeFileSha256(build.OutputPath);
            if (build.PageCount != currentRevision.PageCount ||
                !renderedHash.Equals(currentRevision.PdfSha256, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            List<StudioCloudAlbumSection> manifest = CreateCanonicalComponentManifest(
                build,
                activeServerSources,
                currentRevision.SectionManifest);
            return await account.SetAlbumComponentManifestAsync(
                projectId,
                serverAlbum.AlbumId,
                currentRevision.RevisionId,
                state.Project.Cloud.ServerSnapshot.ConcurrencyToken,
                currentRevision.RevisionId,
                manifest);
        }
        finally
        {
            if (ProjectWorkspacePaths.IsInside(root, workFolder) && Directory.Exists(workFolder))
            {
                try
                {
                    Directory.Delete(workFolder, recursive: true);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }

    private static bool HasCompleteComponentManifest(StudioCloudAlbumRevision revision)
        => StudioAlbumComponentIdentity.IsMergeReady(
            revision.SectionManifest ?? [],
            revision.PageCount);

    private static bool ComponentManifestsEqual(
        IReadOnlyList<StudioCloudAlbumSection> left,
        IReadOnlyList<StudioCloudAlbumSection> right)
    {
        if (left.Count != right.Count ||
            left.Select(item => item.Code)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count() != left.Count ||
            right.Select(item => item.Code)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count() != right.Count)
        {
            return false;
        }

        Dictionary<string, StudioCloudAlbumSection> rightByCode = right
            .ToDictionary(item => item.Code, StringComparer.OrdinalIgnoreCase);
        return left.All(item =>
            rightByCode.TryGetValue(item.Code, out StudioCloudAlbumSection? other) &&
            item.Order == other.Order &&
            item.Label.Equals(other.Label, StringComparison.Ordinal) &&
            item.OwnerEmail.Equals(other.OwnerEmail, StringComparison.OrdinalIgnoreCase) &&
            item.SourceKey.Equals(other.SourceKey, StringComparison.OrdinalIgnoreCase) &&
            item.ComponentKind.Equals(other.ComponentKind, StringComparison.OrdinalIgnoreCase) &&
            item.SectionKey.Equals(other.SectionKey, StringComparison.OrdinalIgnoreCase) &&
            item.SequenceKey.Equals(other.SequenceKey, StringComparison.OrdinalIgnoreCase) &&
            item.PageNumbers.SequenceEqual(other.PageNumbers) &&
            ComponentPagesEqual(item.Pages, other.Pages));
    }

    internal static List<StudioCloudAlbumComponentPage> RebaseComponentPages(
        StudioCloudAlbumSection component)
    {
        IReadOnlyList<int> physicalPages = (component.PageNumbers ?? [])
            .Distinct()
            .Order()
            .ToArray();
        IReadOnlyList<StudioCloudAlbumComponentPage> descriptors =
            component.Pages ?? [];
        if (descriptors.Count == 0)
            return [];

        Dictionary<int, int> relativeByPhysical = physicalPages
            .Select((pageNumber, index) => new
            {
                pageNumber,
                Relative = index + 1,
            })
            .ToDictionary(item => item.pageNumber, item => item.Relative);
        if (descriptors.Count != physicalPages.Count ||
            descriptors.Any(page => !relativeByPhysical.ContainsKey(
                page.PageNumber)))
        {
            throw new InvalidDataException(
                $"Album component '{component.Code}' has inconsistent stable page metadata.");
        }

        return descriptors
            .OrderBy(page => relativeByPhysical[page.PageNumber])
            .Select(page => new StudioCloudAlbumComponentPage
            {
                PageNumber = relativeByPhysical[page.PageNumber],
                PageKey = page.PageKey,
                SortKey = page.SortKey,
                SectionKey = page.SectionKey,
                Title = page.Title,
                SequenceKey = page.SequenceKey,
            })
            .ToList();
    }

    private static bool ComponentPagesEqual(
        IReadOnlyList<StudioCloudAlbumComponentPage>? left,
        IReadOnlyList<StudioCloudAlbumComponentPage>? right)
    {
        IReadOnlyList<StudioCloudAlbumComponentPage> first = left ?? [];
        IReadOnlyList<StudioCloudAlbumComponentPage> second = right ?? [];
        return first.Count == second.Count &&
            first.Zip(second).All(pair =>
                pair.First.PageNumber == pair.Second.PageNumber &&
                string.Equals(
                    pair.First.PageKey,
                    pair.Second.PageKey,
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    pair.First.SortKey,
                    pair.Second.SortKey,
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    pair.First.SectionKey,
                    pair.Second.SectionKey,
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    pair.First.SequenceKey,
                    pair.Second.SequenceKey,
                    StringComparison.OrdinalIgnoreCase));
    }

    private string CanonicalPendingComponentCode(string code, string ownerEmail)
    {
        string normalized = (code ?? "").Trim();
        if (normalized.Equals(ProjectCloudSyncMetadata.ApprovedAtdComponentCode, StringComparison.OrdinalIgnoreCase))
            return StudioAlbumComponentIdentity.SourceCode(ownerEmail, StudioAlbumComponentIdentity.AtdSourceKey);
        if (normalized.Equals(ProjectCloudSyncMetadata.VisualizationsComponentCode, StringComparison.OrdinalIgnoreCase))
            return StudioAlbumComponentIdentity.SourceCode(ownerEmail, StudioAlbumComponentIdentity.VisualizationSourceKey);
        normalized = StudioAlbumComponentIdentity.CanonicalComponentCode(
            state.Project,
            normalized);
        if (StudioAlbumComponentIdentity.IsOwnedSourceCode(normalized))
            return normalized;
        if (normalized.StartsWith("source:", StringComparison.OrdinalIgnoreCase))
        {
            string identity = normalized["source:".Length..].Trim();
            ProjectDesignSource? source =
                StudioLegacySourceResolver.Resolve(
                    state.Project,
                    identity);
            if (source is not null)
            {
                string sourceOwner =
                    ProjectCloudSyncMetadata.CloudOwnerEmail(source);
                if (string.IsNullOrWhiteSpace(sourceOwner))
                    sourceOwner = ownerEmail;
                return StudioAlbumComponentIdentity.SourceCode(
                    sourceOwner,
                    ProjectCloudSyncMetadata.CloudSourceKey(source));
            }
        }
        return normalized;
    }

    /// <remarks>
    /// Only an album that draws sub-covers can owe one. Anywhere else a pending
    /// sub-cover is settled as a removal - it is not in the album, so it is done
    /// - instead of waiting for a page the album never draws (Batnasan,
    /// 2026-10-20).
    /// </remarks>
    private bool IsCurrentBuildingSubCover(string componentCode)
    {
        if (!AlbumBuilder.RendersBuildingSubCovers(state.Album))
            return false;
        string code = StudioAlbumComponentIdentity.CanonicalBuildingSubCoverCode(
            state.Project,
            componentCode);
        return state.Project.BuildingGroups.Any(group =>
            ProjectCloudSyncMetadata.BuildingSubCoverComponentCode(group)
                .Equals(code, StringComparison.OrdinalIgnoreCase));
    }

    private static bool MatchesRequestedComponentCode(
        StudioCloudAlbumSection component,
        string requestedCode)
    {
        string requested = (requestedCode ?? "").Trim();
        if (component.Code.Equals(requested, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!IsSourceComponent(component) ||
            !StudioAlbumComponentIdentity.IsOwnedSourceCode(requested) ||
            StudioAlbumComponentIdentity.TryGetSourceSlice(
                requested,
                out _,
                out _))
        {
            return false;
        }

        return StudioAlbumComponentIdentity.BaseSourceCode(component.Code)
            .Equals(
                StudioAlbumComponentIdentity.BaseSourceCode(requested),
                StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesAnyPendingSource(
        StudioCloudAlbumSection component,
        IReadOnlyList<ProjectSourceSyncCandidate> pendingSources,
        string currentOwnerEmail) =>
        pendingSources.Any(source =>
            MatchesPendingSource(component, source, currentOwnerEmail));

    private static bool MatchesPendingSource(
        StudioCloudAlbumSection component,
        ProjectSourceSyncCandidate source,
        string currentOwnerEmail)
    {
        if (!IsSourceComponent(component))
            return false;

        string sourceOwner = ProjectCloudSyncMetadata.CloudOwnerEmail(source.Source);
        if (string.IsNullOrWhiteSpace(sourceOwner))
            sourceOwner = (currentOwnerEmail ?? "").Trim().ToLowerInvariant();
        string expectedBaseCode = StudioAlbumComponentIdentity.SourceCode(
            sourceOwner,
            source.SourceKey);

        if (StudioAlbumComponentIdentity.IsOwnedSourceCode(component.Code))
        {
            return StudioAlbumComponentIdentity.BaseSourceCode(component.Code)
                .Equals(expectedBaseCode, StringComparison.OrdinalIgnoreCase);
        }

        return component.SourceKey.Equals(
                source.SourceKey,
                StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(component.OwnerEmail) ||
             component.OwnerEmail.Equals(
                 sourceOwner,
                 StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsSourceComponent(StudioCloudAlbumSection component) =>
        StudioAlbumComponentIdentity.IsSourceComponent(component);

    private static IEnumerable<StudioCloudAlbumSection> StaleSourceComponents(
        IReadOnlyList<StudioCloudAlbumSection> selected,
        IEnumerable<StudioCloudAlbumSection> current,
        IReadOnlyList<ProjectSourceSyncCandidate> pendingSources,
        string ownerEmail,
        IReadOnlyList<StudioCloudAlbumSection> rendered)
    {
        // What this device's build still draws is never stale (Batnasan R12).
        HashSet<string> renderedCodes = (rendered ?? [])
            .Select(component => component.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> selectedCodes = selected
            .Where(IsSourceComponent)
            .Select(component => component.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> selectedBaseCodes = selected
            .Where(component =>
                IsSourceComponent(component) &&
                StudioAlbumComponentIdentity.IsOwnedSourceCode(component.Code))
            .Select(component =>
                StudioAlbumComponentIdentity.BaseSourceCode(component.Code))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return current.Where(component =>
        {
            if (!IsSourceComponent(component) ||
                selectedCodes.Contains(component.Code) ||
                renderedCodes.Contains(component.Code))
            {
                return false;
            }

            bool replacedByRenderedSlice =
                StudioAlbumComponentIdentity.IsOwnedSourceCode(component.Code) &&
                selectedBaseCodes.Contains(
                    StudioAlbumComponentIdentity.BaseSourceCode(component.Code));
            return replacedByRenderedSlice ||
                MatchesAnyPendingSource(component, pendingSources, ownerEmail);
        });
    }

    private static void AddStaleSourceComponentRemovalPatches(
        ICollection<AlbumComponentPdfPatch> patches,
        IReadOnlyList<StudioCloudAlbumSection> selected,
        IEnumerable<StudioCloudAlbumSection> current,
        IReadOnlyList<ProjectSourceSyncCandidate> pendingSources,
        string ownerEmail,
        IReadOnlyList<StudioCloudAlbumSection> rendered)
    {
        foreach (StudioCloudAlbumSection component in StaleSourceComponents(
                     selected,
                     current,
                     pendingSources,
                     ownerEmail,
                     rendered))
        {
            if (patches.Any(patch => patch.Code.Equals(
                    component.Code,
                    StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            patches.Add(new AlbumComponentPdfPatch(
                component.Code,
                component.Order,
                "",
                Remove: true));
        }
    }

    private static void AddStaleSourceComponentRemovalUploads(
        ICollection<StudioAlbumComponentUpload> uploads,
        IReadOnlyList<StudioCloudAlbumSection> selected,
        IEnumerable<StudioCloudAlbumSection> current,
        IReadOnlyList<ProjectSourceSyncCandidate> pendingSources,
        string ownerEmail,
        IReadOnlyList<StudioCloudAlbumSection> rendered)
    {
        foreach (StudioCloudAlbumSection component in StaleSourceComponents(
                     selected,
                     current,
                     pendingSources,
                     ownerEmail,
                     rendered))
        {
            if (uploads.Any(upload => upload.Code.Equals(
                    component.Code,
                    StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            uploads.Add(new StudioAlbumComponentUpload(
                component.Code,
                component.Label,
                component.Order,
                "",
                Remove: true,
                SourceKey: component.SourceKey,
                ComponentKind: component.ComponentKind,
                SectionKey: component.SectionKey,
                SequenceKey: component.SequenceKey));
        }
    }

    private void AddLegacyComponentMigrationRemovals(
        ICollection<StudioAlbumComponentUpload> uploads,
        IReadOnlyList<StudioCloudAlbumSection> selected,
        IReadOnlyDictionary<string, StudioCloudAlbumSection> currentByCode)
    {
        foreach (StudioCloudAlbumSection component in selected.Where(item =>
                     item.ComponentKind.Equals(
                         StudioAlbumComponentIdentity.SourceComponentKind,
                         StringComparison.OrdinalIgnoreCase)))
        {
            string legacyCode = component.SourceKey switch
            {
                StudioAlbumComponentIdentity.AtdSourceKey => ProjectCloudSyncMetadata.ApprovedAtdComponentCode,
                StudioAlbumComponentIdentity.VisualizationSourceKey => ProjectCloudSyncMetadata.VisualizationsComponentCode,
                _ => "source:" + component.SourceKey,
            };
            if (!currentByCode.TryGetValue(legacyCode, out StudioCloudAlbumSection? legacy) ||
                uploads.Any(item => item.Code.Equals(legacyCode, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            if (!component.SourceKey.Equals(
                    StudioAlbumComponentIdentity.AtdSourceKey,
                    StringComparison.OrdinalIgnoreCase) &&
                !component.SourceKey.Equals(
                    StudioAlbumComponentIdentity.VisualizationSourceKey,
                    StringComparison.OrdinalIgnoreCase) &&
                !StudioLegacySourceResolver.CanRetireUnqualifiedComponent(
                    state.Project,
                    component.SourceKey,
                    component.OwnerEmail))
            {
                continue;
            }
            uploads.Add(new StudioAlbumComponentUpload(
                legacy.Code,
                legacy.Label,
                legacy.Order,
                "",
                Remove: true,
                SourceKey: legacy.SourceKey,
                ComponentKind: legacy.ComponentKind,
                SectionKey: legacy.SectionKey,
                SequenceKey: legacy.SequenceKey));
        }
    }

    private void AddCanonicalAliasMigrationRemovals(
        ICollection<StudioAlbumComponentUpload> uploads,
        IReadOnlyList<StudioCloudAlbumSection> selected,
        IEnumerable<StudioCloudAlbumSection> current)
    {
        HashSet<string> selectedCodes = selected
            .Select(component => component.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (StudioCloudAlbumSection component in current)
        {
            string canonicalCode = StudioAlbumComponentIdentity.CanonicalComponentCode(
                state.Project,
                component.Code);
            if (canonicalCode.Equals(component.Code, StringComparison.OrdinalIgnoreCase) ||
                !selectedCodes.Contains(canonicalCode) ||
                uploads.Any(upload => upload.Code.Equals(
                    component.Code,
                    StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            uploads.Add(new StudioAlbumComponentUpload(
                component.Code,
                component.Label,
                component.Order,
                "",
                Remove: true,
                SourceKey: component.SourceKey,
                ComponentKind: component.ComponentKind,
                SectionKey: component.SectionKey,
                SequenceKey: component.SequenceKey));
        }
    }

    private bool HasOwnedAtdDocuments(string ownerEmail) =>
        state.Project.Foundation.PlanningTask.Documents.Any(document =>
            document.Category.Equals(ProjectDocumentCategories.ApprovedPlanningTask, StringComparison.OrdinalIgnoreCase) &&
            document.IsAvailable &&
            !document.IsCloudPlaceholder &&
            IsDocumentOwnedBy(document, ownerEmail));

    private bool IsDocumentOwnedBy(ProjectFileReference document, string ownerEmail) =>
        state.ProjectPath is not null &&
        StudioAuxiliarySourceLocalityPolicy.IsLocalDocument(
            state.Project,
            document,
            ownerEmail,
            StudioDeviceIdentity.Fingerprint,
            StudioAuxiliarySourceLocalityPolicy.HasVerifiedPayload(
                state.ProjectPath,
                document));

    private void MarkOwnedAtdDocumentsSynced(string ownerEmail)
    {
        foreach (ProjectFileReference document in state.Project.Foundation.PlanningTask.Documents.Where(document =>
                     document.Category.Equals(ProjectDocumentCategories.ApprovedPlanningTask, StringComparison.OrdinalIgnoreCase) &&
                     IsDocumentOwnedBy(document, ownerEmail) &&
                     !document.IsCloudPlaceholder))
        {
            if (string.IsNullOrWhiteSpace(document.CloudContributionId))
                document.CloudContributionId = Guid.NewGuid().ToString("N");
            document.CloudSyncStatus = ProjectDocumentCloudSyncStatuses.Synced;
        }
        state.Project.Foundation.PlanningTask.DocumentCloudSyncStatus =
            ProjectDocumentCloudSyncStatuses.Synced;
    }

    private string CurrentCloudOwnerEmail()
    {
        string owner = (account.Current?.Email ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(owner))
            throw new InvalidOperationException("Cloud source contribution requires a signed-in account.");
        return owner;
    }

    private sealed record AlbumComponentIdentity(
        string Code,
        string OwnerEmail,
        string SourceKey,
        string ComponentKind)
    {
        public static AlbumComponentIdentity Generated(string code) => new(
            code,
            "",
            "",
            StudioAlbumComponentIdentity.GeneratedComponentKind);

        public static AlbumComponentIdentity Source(
            string ownerEmail,
            string sourceKey,
            string sectionKey = "",
            string sequenceKey = "") => new(
            StudioAlbumComponentIdentity.SourceSliceCode(
                ownerEmail,
                sourceKey,
                sectionKey,
                sequenceKey),
            ownerEmail.Trim().ToLowerInvariant(),
            sourceKey.Trim(),
            StudioAlbumComponentIdentity.SourceComponentKind);

        public static AlbumComponentIdentity SiteContext(
            string ownerEmail,
            string sourceKey) => new(
            ProjectCloudSyncMetadata.SiteContextComponentCode,
            ownerEmail.Trim().ToLowerInvariant(),
            sourceKey.Trim(),
            StudioAlbumComponentIdentity.SiteContextComponentKind);
    }

    private sealed record AlbumComponentMergeOutcome(
        StudioCloudAlbumRevision Revision,
        int ComponentCount,
        IReadOnlyList<string> ComponentCodes,
        IReadOnlyList<string> DeferredComponentCodes);

    private sealed record CanonicalTitleBlockPreview(
        string Path,
        string Sha256,
        string Signature,
        int PageCount);

    private sealed record CanonicalTitleBlockPublicationOutcome(
        StudioCloudAlbumRevision Revision,
        string Signature,
        bool Uploaded);
}
