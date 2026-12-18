using ErkS.Platform.Core;
using ErkS.Platform.Pdf;
using PdfSharp.Pdf.IO;

namespace ErkS.Platform.Core.Tests;

public sealed class SiteContextMapTests : IDisposable
{
    private readonly string workDirectory = Path.Combine(
        Path.GetTempPath(),
        "erks-site-context-" + Guid.NewGuid().ToString("N"));

    public SiteContextMapTests()
    {
        Directory.CreateDirectory(workDirectory);
    }

    [Fact]
    public void Normalize_ClampsExtentAndKeepsProjectOwnership()
    {
        var source = new ProjectSiteContextMap
        {
            LocationScheme = new ProjectMapViewport
            {
                ProviderId = "unknown-provider",
                CenterLatitude = 1000,
                CenterLongitude = -1000,
                Zoom = 99,
            },
        };

        source.Normalize("project-1");

        Assert.Equal("project-1", source.OwnerProjectId);
        Assert.Equal(ProjectMapProviderIds.OpenStreetMap, source.LocationScheme.ProviderId);
        Assert.Equal(85, source.LocationScheme.CenterLatitude);
        Assert.Equal(-180, source.LocationScheme.CenterLongitude);
        Assert.Equal(22, source.LocationScheme.Zoom);
        Assert.Equal(ProjectMapViewportKinds.SurroundingsOverview, source.SurroundingsOverview.Kind);
    }

    [Fact]
    public void Normalize_KeepsCoverageZoomSeparateFromCaptureDetailZoom()
    {
        var legacy = new ProjectMapViewport { Zoom = 12, DetailZoom = 0 };
        var detailed = new ProjectMapViewport { Zoom = 12, DetailZoom = 14 };
        var invalidLowerDetail = new ProjectMapViewport { Zoom = 16, DetailZoom = 10 };

        legacy.Normalize(ProjectMapViewportKinds.LocationScheme);
        detailed.Normalize(ProjectMapViewportKinds.LocationScheme);
        invalidLowerDetail.Normalize(ProjectMapViewportKinds.LocationScheme);

        Assert.Equal(12, legacy.Zoom);
        Assert.Equal(12, legacy.DetailZoom);
        Assert.Equal(12, detailed.Zoom);
        Assert.Equal(14, detailed.DetailZoom);
        Assert.Equal(16, invalidLowerDetail.Zoom);
        Assert.Equal(16, invalidLowerDetail.DetailZoom);
    }

    [Fact]
    public void Normalize_RepairsMapAnnotationsAndKeepsEachViewportIndependent()
    {
        var location = new ProjectMapViewport
        {
            Landmarks =
            [
                new ProjectMapLandmark
                {
                    Id = "site",
                    Number = 1,
                    Name = "Төслийн байршил",
                    Coordinate = new ProjectGeoCoordinate
                    {
                        Longitude = 106.91,
                        Latitude = 47.91,
                    },
                    IsProjectSite = true,
                },
                new ProjectMapLandmark
                {
                    Id = "center",
                    Number = 1,
                    Name = "Хотын төв",
                    Coordinate = new ProjectGeoCoordinate
                    {
                        Longitude = 106.92,
                        Latitude = 47.92,
                    },
                },
            ],
            DistanceMeasures =
            [
                new ProjectMapDistanceMeasure
                {
                    Id = "route",
                    Path =
                    [
                        new ProjectGeoCoordinate { Longitude = 106.91, Latitude = 47.91 },
                        new ProjectGeoCoordinate { Longitude = 106.92, Latitude = 47.92 },
                    ],
                },
            ],
            RadiusMeasures =
            [
                new ProjectMapRadiusMeasure
                {
                    Id = "radius",
                    Center = new ProjectGeoCoordinate
                    {
                        Longitude = 106.91,
                        Latitude = 47.91,
                    },
                    RadiusMeters = 1500,
                    RadiiMeters = [1500, 3000],
                },
            ],
        };

        location.Normalize(ProjectMapViewportKinds.LocationScheme);
        ProjectMapViewport overview = location.Clone();
        overview.Normalize(ProjectMapViewportKinds.SurroundingsOverview);
        overview.Landmarks[0].Name = "Өөр нэр";
        overview.DistanceMeasures[0].Path[0].Longitude = 100;
        overview.RadiusMeasures[0].RadiiMeters[0] = 500;

        Assert.Equal([1, 2], location.Landmarks.Select(item => item.Number));
        Assert.Equal("Төслийн байршил", location.Landmarks[0].Name);
        Assert.Equal(106.91, location.DistanceMeasures[0].Path[0].Longitude);
        Assert.Equal(1500, location.RadiusMeasures[0].RadiusMeters);
        Assert.Equal([1500d, 3000d], location.RadiusMeasures[0].RadiiMeters);
    }

    [Fact]
    public void RadiusMeasure_NormalizeMigratesLegacyValueAndKeepsDistinctConcentricRings()
    {
        var legacy = new ProjectMapRadiusMeasure { RadiusMeters = 2400 };
        var multiple = new ProjectMapRadiusMeasure
        {
            RadiusMeters = 999,
            RadiiMeters = [3000, 1500, 1500, double.NaN, -1],
            RingColors = ["#e5484d", "#1668dc", "#087f8c", "#f0a51a", "#15181d"],
        };

        legacy.Normalize();
        multiple.Normalize();
        ProjectMapRadiusMeasure clone = multiple.Clone();
        clone.RingColors[0] = "#15181d";

        Assert.Equal([2400d], legacy.RadiiMeters);
        Assert.Equal(2400, legacy.RadiusMeters);
        Assert.Equal([1500d, 3000d], multiple.RadiiMeters);
        Assert.Equal(["#1668dc", "#e5484d"], multiple.RingColors);
        Assert.Equal(1500, multiple.RadiusMeters);
        Assert.Equal("#1668dc", multiple.Color);
        Assert.Equal("#1668dc", multiple.RingColors[0]);
    }

    [Fact]
    public void TemplateEnsure_MigratesLegacySiteContextToStudioGeneratedPage()
    {
        AlbumDefinition definition = BuildingArchitectureConceptAlbumTemplate.CreateDefinition("Album");
        AlbumCompositionItem siteContext = Assert.Single(
            definition.Composition,
            item => item.Id == "site-context");
        siteContext.Kind = AlbumCompositionKind.SourceSlot;
        siteContext.GeneratedPageKind = AlbumGeneratedPageKind.None;
        siteContext.Title = "ОРЧНЫ ТОЙМ";
        siteContext.MatchNameTerms = ["ОРЧНЫ ТОЙМ"];

        bool changed = BuildingArchitectureConceptAlbumTemplate.Ensure(definition);

        Assert.True(changed);
        Assert.Equal(AlbumCompositionKind.Generated, siteContext.Kind);
        Assert.Equal(AlbumGeneratedPageKind.SiteContext, siteContext.GeneratedPageKind);
        Assert.Equal("БАЙРШЛЫН СХЕМ / ОРЧНЫ ТОЙМ", siteContext.Title);
        Assert.Empty(siteContext.MatchNameTerms);
    }

    [Fact]
    public void Sequencer_DoesNotRenderLegacySourcePageForGeneratedSiteContextSlot()
    {
        AlbumDefinition definition = BuildingArchitectureConceptAlbumTemplate.CreateDefinition("Album");
        var pages = new[]
        {
            new AlbumPageDefinition
            {
                SheetKey = "legacy-source|site-context",
                TemplateSlotId = "site-context",
            },
        };

        IReadOnlyList<ConceptAlbumSourcePage> sequence =
            BuildingArchitectureConceptAlbumSequencer.Create(
                definition,
                pages,
                new SheetLibrary(),
                []);

        Assert.Empty(sequence);
    }

    [Fact]
    public void AlbumStore_RoundTripsBothIndependentMapExtents()
    {
        string path = Path.Combine(workDirectory, "map.erksalbum");
        var project = new AlbumProject
        {
            ProjectId = "project-map",
            SiteContext = new ProjectSiteContextMap
            {
                OwnerProjectId = "project-map",
                LocationScheme = new ProjectMapViewport
                {
                    Kind = ProjectMapViewportKinds.LocationScheme,
                    ProviderId = ProjectMapProviderIds.OpenTopoMap,
                    CenterLatitude = 47.91,
                    CenterLongitude = 106.91,
                    Zoom = 16,
                    DetailZoom = 17,
                    SnapshotRelativePath = "assets/site-context/location-scheme.png",
                    Landmarks =
                    [
                        new ProjectMapLandmark
                        {
                            Id = "site",
                            Number = 1,
                            Name = "Төслийн байршил",
                            Coordinate = new ProjectGeoCoordinate
                            {
                                Longitude = 106.91,
                                Latitude = 47.91,
                            },
                            Color = "#e5484d",
                            Size = 1.15,
                            IsProjectSite = true,
                        },
                    ],
                    DistanceMeasures =
                    [
                        new ProjectMapDistanceMeasure
                        {
                            Id = "city-center",
                            Name = "Хотын төв",
                            Path =
                            [
                                new ProjectGeoCoordinate { Longitude = 106.91, Latitude = 47.91 },
                                new ProjectGeoCoordinate { Longitude = 106.92, Latitude = 47.92 },
                            ],
                        },
                    ],
                    RadiusMeasures =
                    [
                        new ProjectMapRadiusMeasure
                        {
                            Id = "radius",
                            Name = "1.5 км",
                            Center = new ProjectGeoCoordinate
                            {
                                Longitude = 106.91,
                                Latitude = 47.91,
                            },
                            RadiusMeters = 1500,
                            RadiiMeters = [1500, 3000],
                        },
                    ],
                },
                SurroundingsOverview = new ProjectMapViewport
                {
                    Kind = ProjectMapViewportKinds.SurroundingsOverview,
                    ProviderId = ProjectMapProviderIds.GoogleSatellite,
                    CenterLatitude = 47.90,
                    CenterLongitude = 106.90,
                    Zoom = 12,
                    DetailZoom = 14,
                    SnapshotRelativePath = "assets/site-context/surroundings-overview.png",
                },
                PlanFeatures = new ProjectSitePlanFeatures
                {
                    SourceId = "citygen-source",
                    SourceManifestSha256 = new string('a', 64),
                    Roads =
                    [
                        new ProjectSiteRoadOverlay
                        {
                            Id = "road-1",
                            Name = "Main road",
                            Path =
                            [
                                new ProjectGeoCoordinate { Longitude = 106.90, Latitude = 47.90 },
                                new ProjectGeoCoordinate { Longitude = 106.91, Latitude = 47.91 },
                            ],
                        },
                    ],
                    Buildings =
                    [
                        new ProjectSiteBuildingOverlay
                        {
                            Id = "building-1",
                            Number = "B-01",
                            Name = "Office",
                            Ring =
                            [
                                new ProjectGeoCoordinate { Longitude = 106.90, Latitude = 47.90 },
                                new ProjectGeoCoordinate { Longitude = 106.91, Latitude = 47.90 },
                                new ProjectGeoCoordinate { Longitude = 106.91, Latitude = 47.91 },
                                new ProjectGeoCoordinate { Longitude = 106.90, Latitude = 47.90 },
                            ],
                        },
                    ],
                },
            },
        };

        AlbumProjectStore.Save(project, path);
        AlbumProject loaded = AlbumProjectStore.Load(path);

        Assert.Equal(ProjectMapProviderIds.OpenTopoMap, loaded.SiteContext.LocationScheme.ProviderId);
        Assert.Equal(16, loaded.SiteContext.LocationScheme.Zoom);
        Assert.Equal(17, loaded.SiteContext.LocationScheme.DetailZoom);
        Assert.Equal(ProjectMapProviderIds.GoogleSatellite, loaded.SiteContext.SurroundingsOverview.ProviderId);
        Assert.Equal(12, loaded.SiteContext.SurroundingsOverview.Zoom);
        Assert.Equal(14, loaded.SiteContext.SurroundingsOverview.DetailZoom);
        Assert.NotEqual(
            loaded.SiteContext.LocationScheme.SnapshotRelativePath,
            loaded.SiteContext.SurroundingsOverview.SnapshotRelativePath);
        Assert.Equal("Main road", Assert.Single(loaded.SiteContext.PlanFeatures.Roads).Name);
        Assert.Equal("B-01", Assert.Single(loaded.SiteContext.PlanFeatures.Buildings).Number);
        Assert.Equal(
            "Төслийн байршил",
            Assert.Single(loaded.SiteContext.LocationScheme.Landmarks).Name);
        Assert.Equal(
            2,
            Assert.Single(loaded.SiteContext.LocationScheme.DistanceMeasures).Path.Count);
        Assert.Equal(
            1500,
            Assert.Single(loaded.SiteContext.LocationScheme.RadiusMeasures).RadiusMeters);
        Assert.Equal(
            [1500d, 3000d],
            Assert.Single(loaded.SiteContext.LocationScheme.RadiusMeasures).RadiiMeters);
    }

    [Fact]
    public void WorkspaceRecovery_RestoresOrphanedSiteContextSnapshots()
    {
        string projectFolder = Path.Combine(workDirectory, "map-project");
        string projectPath = Path.Combine(projectFolder, ProjectWorkspace.DefaultFileName);
        string assetFolder = Path.Combine(projectFolder, "assets", "site-context");
        Directory.CreateDirectory(assetFolder);
        byte[] onePixelPng = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
        File.WriteAllBytes(Path.Combine(assetFolder, "location-scheme.png"), onePixelPng);
        File.WriteAllBytes(Path.Combine(assetFolder, "surroundings-overview.png"), onePixelPng);

        ProjectWorkspace project = ProjectWorkspaceStore.Create("MAP-001", "Map project");
        ProjectWorkspaceStore.Save(project, projectPath);

        bool recovered = ProjectWorkspaceStore.RecoverSiteContextSnapshots(project, projectPath);
        ProjectWorkspaceStore.Save(project, projectPath);
        ProjectWorkspace loaded = ProjectWorkspaceStore.Load(projectPath);

        Assert.True(recovered);
        Assert.Equal(
            "assets/site-context/location-scheme.png",
            loaded.SiteContext.LocationScheme.SnapshotRelativePath);
        Assert.Equal(
            "assets/site-context/surroundings-overview.png",
            loaded.SiteContext.SurroundingsOverview.SnapshotRelativePath);
        Assert.Equal(1, loaded.SiteContext.LocationScheme.SnapshotPixelWidth);
        Assert.Equal(1, loaded.SiteContext.LocationScheme.SnapshotPixelHeight);
        Assert.NotEmpty(loaded.SiteContext.LocationScheme.SnapshotSha256);
        Assert.NotNull(loaded.SiteContext.UpdatedAtUtc);
    }

    [Fact]
    public void CityGenProjectSiteReconciler_ImportsOnlyLinkedSidecarAndSkipsUnchangedContent()
    {
        string drawingPath = Path.Combine(workDirectory, "general-plan.dwg");
        string sidecarPath = Path.Combine(workDirectory, "general-plan.erks-citygen-site.json");
        File.WriteAllText(drawingPath, "test drawing placeholder");
        WriteCityGenSidecar(sidecarPath, areaSquareMeters: 12_345, eastLongitude: 106.92);

        ProjectWorkspace project = ProjectWorkspaceStore.Create("MAP-002", "CityGen map project");
        project.Sources.Add(new ProjectDesignSource
        {
            Id = "citygen-source",
            Kind = DesignSourceKind.CityGen,
            Name = "CityGen - General plan",
            NativeDocumentTitle = "general-plan.dwg",
            NativeDocumentPath = drawingPath,
        });

        CityGenProjectSiteReconciliationResult imported =
            CityGenProjectSiteReconciler.Reconcile(project);
        CityGenProjectSiteReconciliationResult unchanged =
            CityGenProjectSiteReconciler.Reconcile(project);

        Assert.True(imported.Changed);
        Assert.True(imported.Imported);
        Assert.Equal("citygen-source", imported.SourceId);
        Assert.Equal("citygen-source", project.SiteContext.Boundary.SourceId);
        Assert.Equal("general-plan.dwg", project.SiteContext.Boundary.SourceDocumentName);
        Assert.Equal(32648, project.SiteContext.Boundary.SourceEpsg);
        Assert.Equal(12_345, project.SiteContext.Boundary.AreaSquareMeters);
        Assert.True(project.SiteContext.Boundary.HasGeometry);
        Assert.Empty(project.SiteContext.PlanFeatures.Roads);
        Assert.Empty(project.SiteContext.PlanFeatures.Buildings);
        Assert.Equal("citygen-source", project.SiteContext.PlanFeatures.SourceId);
        Assert.Equal(
            project.SiteContext.Boundary.SourceManifestSha256,
            project.SiteContext.PlanFeatures.SourceManifestSha256);
        Assert.InRange(project.SiteContext.LocationScheme.CenterLongitude, 106.91, 106.93);
        Assert.False(unchanged.Changed);
        Assert.False(unchanged.Imported);

        ProjectWorkspace unrelated = ProjectWorkspaceStore.Create("MAP-003", "Unrelated project");
        CityGenProjectSiteReconciliationResult unrelatedResult =
            CityGenProjectSiteReconciler.Reconcile(unrelated);

        Assert.False(unrelatedResult.Changed);
        Assert.False(unrelated.SiteContext.Boundary.HasGeometry);
        Assert.False(unrelated.SiteContext.PlanFeatures.HasGeometry);
    }

    [Fact]
    public void ErkSCadGeneralPlanSource_SuppliesSiteFromInboxManifestAndControlsSiteContext()
    {
        string inbox = Path.Combine(workDirectory, "ec-source", "deliveries");
        Directory.CreateDirectory(inbox);
        string sidecarPath = Path.Combine(inbox, CityGenProjectSiteManifestContract.ErkSCadInboxFileName);
        WriteCityGenSidecar(sidecarPath, areaSquareMeters: 4_321, eastLongitude: 106.92, includePlanFeatures: true);

        ProjectWorkspace project = ProjectWorkspaceStore.Create("MAP-EC", "Erk-S CAD map project");
        var source = new ProjectDesignSource
        {
            Id = "ec-source",
            Kind = DesignSourceKind.ErkSCad,
            Name = "EC - General plan",
            NativeDocumentTitle = "plan.erks",
            NativeDocumentPath = Path.Combine(workDirectory, "plan.erks"),
            InboxFolder = inbox,
        };
        ProjectDesignSourceClassification.SetExplicitPurpose(source, ProjectDesignSourcePurpose.GeneralPlan);
        project.Sources.Add(source);

        Assert.Equal(sidecarPath, CityGenProjectSiteManifestContract.ResolveSidecarPath(source));
        Assert.Contains(sidecarPath, CityGenProjectSiteReconciler.EnumerateSidecarPaths(project.Sources));

        CityGenProjectSiteReconciliationResult imported = CityGenProjectSiteReconciler.Reconcile(project);

        Assert.True(imported.Imported);
        Assert.Equal("ec-source", project.SiteContext.Boundary.SourceId);
        Assert.Equal(4_321, project.SiteContext.Boundary.AreaSquareMeters);
        Assert.NotEmpty(project.SiteContext.PlanFeatures.Roads);
        Assert.NotEmpty(project.SiteContext.PlanFeatures.Buildings);

        ProjectSiteContextEditAuthority authority =
            ProjectSiteContextEditingPolicy.Resolve(project, "owner@erks.local");
        Assert.True(authority.CanEdit, authority.Message);
        Assert.Equal("ec-source", authority.SourceId);
    }

    [Fact]
    public void ErkSCadSourceWithoutGeneralPlanPurpose_DoesNotControlSiteContext()
    {
        ProjectWorkspace project = ProjectWorkspaceStore.Create("MAP-EC2", "Erk-S CAD diagrams");
        var source = new ProjectDesignSource
        {
            Id = "ec-diagrams",
            Kind = DesignSourceKind.ErkSCad,
            Name = "EC - Diagrams",
            InboxFolder = Path.Combine(workDirectory, "ec-diagrams"),
        };
        ProjectDesignSourceClassification.SetExplicitPurpose(source, ProjectDesignSourcePurpose.Building);
        project.Sources.Add(source);

        Assert.Empty(CityGenProjectSiteReconciler.EnumerateSidecarPaths(project.Sources));
        Assert.False(ProjectSiteContextEditingPolicy.Resolve(project, "owner@erks.local").CanEdit);
    }

    [Fact]
    public void SiteContextEditingPolicy_AllowsOnlyCanonicalGeneralPlanCustodian()
    {
        ProjectWorkspace project = CloudProjectWithSiteBoundary(
            "site-source",
            "general-plan",
            "architect-a@erks.local");
        project.Cloud.SharedSources.Add(new ProjectCloudSourceReference
        {
            SourceId = "cloud-source-a",
            SourceKey = "general-plan",
            RegisteredBy = "architect-a@erks.local",
            CustodianEmail = "architect-a@erks.local",
            OwnerEmail = "architect-a@erks.local",
            Status = "Registered",
        });
        project.Cloud.SharedAlbumComponents.Add(new ProjectCloudAlbumComponentReference
        {
            Code = ProjectCloudSyncMetadata.SiteContextComponentCode,
            SourceKey = "general-plan",
            OwnerEmail = "architect-a@erks.local",
            ComponentKind = ProjectSiteContextEditingPolicy.SiteContextComponentKind,
        });

        ProjectSiteContextEditAuthority owner =
            ProjectSiteContextEditingPolicy.Resolve(project, "architect-a@erks.local");
        ProjectSiteContextEditAuthority collaborator =
            ProjectSiteContextEditingPolicy.Resolve(project, "architect-b@erks.local");

        Assert.True(owner.CanEdit);
        Assert.Equal("architect-a@erks.local", owner.SourceOwnerEmail);
        Assert.False(collaborator.CanEdit);
        Assert.True(ProjectSiteContextEditingPolicy.MatchesCanonicalSource(
            project,
            project.Sources[0]));
    }

    [Fact]
    public void SiteContextEditingPolicy_FollowsApprovedSourceCustodyTransfer()
    {
        ProjectWorkspace project = CloudProjectWithSiteBoundary(
            "site-source",
            "general-plan",
            "architect-a@erks.local");
        project.Cloud.SharedSources.Add(new ProjectCloudSourceReference
        {
            SourceId = "cloud-source-a",
            SourceKey = "general-plan",
            RegisteredBy = "architect-a@erks.local",
            CustodianEmail = "architect-b@erks.local",
            OwnerEmail = "architect-b@erks.local",
            Status = "Registered",
        });
        project.Cloud.SharedAlbumComponents.Add(new ProjectCloudAlbumComponentReference
        {
            Code = ProjectCloudSyncMetadata.SiteContextComponentCode,
            SourceKey = "general-plan",
            OwnerEmail = "architect-a@erks.local",
            ComponentKind = ProjectSiteContextEditingPolicy.SiteContextComponentKind,
        });

        ProjectSiteContextSourceLock sourceLock =
            Assert.IsType<ProjectSiteContextSourceLock>(
                ProjectSiteContextEditingPolicy.ResolveCanonicalSourceLock(project));
        ProjectSiteContextEditAuthority previousCustodian =
            ProjectSiteContextEditingPolicy.Resolve(project, "architect-a@erks.local");
        ProjectSiteContextEditAuthority currentCustodian =
            ProjectSiteContextEditingPolicy.Resolve(project, "architect-b@erks.local");

        Assert.Equal("architect-a@erks.local", sourceLock.SourceOwnerEmail);
        Assert.Equal("architect-b@erks.local", sourceLock.OwnerEmail);
        Assert.False(previousCustodian.CanEdit);
        Assert.True(currentCustodian.CanEdit);
        Assert.Equal("architect-a@erks.local", currentCustodian.SourceOwnerEmail);
        Assert.True(ProjectSiteContextEditingPolicy.MatchesCanonicalSource(
            project,
            project.Sources[0]));
    }

    [Fact]
    public void CityGenProjectSiteReconciler_PrefersCanonicalContributorWhenSourceKeysMatch()
    {
        string firstDrawingPath = Path.Combine(workDirectory, "first-general-plan.dwg");
        string secondDrawingPath = Path.Combine(workDirectory, "second-general-plan.dwg");
        File.WriteAllText(firstDrawingPath, "first drawing placeholder");
        File.WriteAllText(secondDrawingPath, "second drawing placeholder");
        WriteCityGenSidecar(
            Path.ChangeExtension(firstDrawingPath, ".erks-citygen-site.json"),
            areaSquareMeters: 10_000,
            eastLongitude: 106.90);
        WriteCityGenSidecar(
            Path.ChangeExtension(secondDrawingPath, ".erks-citygen-site.json"),
            areaSquareMeters: 20_000,
            eastLongitude: 107.20);

        ProjectWorkspace project = ProjectWorkspaceStore.Create(
            "MAP-CANONICAL",
            "Canonical CityGen source");
        ProjectDesignSource first = AddCloudSource(
            project,
            "first-source",
            firstDrawingPath,
            "shared-general-plan",
            "architect-a@erks.local");
        _ = AddCloudSource(
            project,
            "second-source",
            secondDrawingPath,
            "shared-general-plan",
            "architect-b@erks.local");
        project.Cloud.SharedSources =
        [
            new ProjectCloudSourceReference
            {
                SourceKey = "shared-general-plan",
                RegisteredBy = "architect-a@erks.local",
                OwnerEmail = "architect-a@erks.local",
                Status = "Registered",
            },
            new ProjectCloudSourceReference
            {
                SourceKey = "shared-general-plan",
                RegisteredBy = "architect-b@erks.local",
                OwnerEmail = "architect-b@erks.local",
                Status = "Registered",
            },
        ];
        project.Cloud.SharedAlbumComponents.Add(new ProjectCloudAlbumComponentReference
        {
            Code = ProjectCloudSyncMetadata.SiteContextComponentCode,
            SourceKey = "shared-general-plan",
            OwnerEmail = "architect-a@erks.local",
            ComponentKind = ProjectSiteContextEditingPolicy.SiteContextComponentKind,
        });

        CityGenProjectSiteReconciliationResult result =
            CityGenProjectSiteReconciler.Reconcile(project);

        Assert.True(result.Changed);
        Assert.Equal(first.Id, result.SourceId);
        Assert.Equal(first.Id, project.SiteContext.Boundary.SourceId);
        Assert.Equal(10_000, project.SiteContext.Boundary.AreaSquareMeters);
    }

    [Fact]
    public void CityGenProjectSiteReconciler_DoesNotReplaceLockedMapWithoutCanonicalLocalSource()
    {
        string drawingPath = Path.Combine(workDirectory, "foreign-general-plan.dwg");
        File.WriteAllText(drawingPath, "foreign drawing placeholder");
        WriteCityGenSidecar(
            Path.ChangeExtension(drawingPath, ".erks-citygen-site.json"),
            areaSquareMeters: 20_000,
            eastLongitude: 107.20);

        ProjectWorkspace project = ProjectWorkspaceStore.Create(
            "MAP-LOCKED",
            "Locked CityGen source");
        _ = AddCloudSource(
            project,
            "foreign-source",
            drawingPath,
            "shared-general-plan",
            "architect-b@erks.local");
        project.SiteContext.Boundary = SiteBoundary("canonical-source", 12_500);
        project.Cloud.SharedSources.Add(new ProjectCloudSourceReference
        {
            SourceKey = "shared-general-plan",
            RegisteredBy = "architect-a@erks.local",
            OwnerEmail = "architect-a@erks.local",
            Status = "Registered",
        });
        project.Cloud.SharedAlbumComponents.Add(new ProjectCloudAlbumComponentReference
        {
            Code = ProjectCloudSyncMetadata.SiteContextComponentCode,
            SourceKey = "shared-general-plan",
            OwnerEmail = "architect-a@erks.local",
            ComponentKind = ProjectSiteContextEditingPolicy.SiteContextComponentKind,
        });

        CityGenProjectSiteReconciliationResult result =
            CityGenProjectSiteReconciler.Reconcile(project);

        Assert.False(result.Changed);
        Assert.Equal("canonical-source", project.SiteContext.Boundary.SourceId);
        Assert.Equal(12_500, project.SiteContext.Boundary.AreaSquareMeters);
    }

    [Fact]
    public void CityGenProjectSiteReconciler_ImportsAndReplacesLinkedPlanFeatures()
    {
        string drawingPath = Path.Combine(workDirectory, "planned-site.dwg");
        string sidecarPath = Path.Combine(workDirectory, "planned-site.erks-citygen-site.json");
        File.WriteAllText(drawingPath, "test drawing placeholder");
        WriteCityGenSidecar(
            sidecarPath,
            areaSquareMeters: 20_000,
            eastLongitude: 106.94,
            includePlanFeatures: true);

        ProjectWorkspace project = ProjectWorkspaceStore.Create("MAP-PLAN", "CityGen plan overlay");
        project.Sources.Add(new ProjectDesignSource
        {
            Id = "planned-citygen-source",
            Kind = DesignSourceKind.CityGen,
            NativeDocumentPath = drawingPath,
        });

        CityGenProjectSiteReconciliationResult imported =
            CityGenProjectSiteReconciler.Reconcile(project);

        Assert.True(imported.Changed);
        ProjectSiteRoadOverlay road = Assert.Single(project.SiteContext.PlanFeatures.Roads);
        Assert.Equal("ROAD-01", road.Id);
        Assert.Equal("Main axis", road.Name);
        Assert.Equal(3, road.Path.Count);
        ProjectSiteBuildingOverlay building =
            Assert.Single(project.SiteContext.PlanFeatures.Buildings);
        Assert.Equal("BUILDING-01", building.Id);
        Assert.Equal("B-01", building.Number);
        Assert.Equal("Office", building.Name);
        Assert.True(building.HasGeometry);
        Assert.Equal(
            project.SiteContext.Boundary.SourceManifestSha256,
            project.SiteContext.PlanFeatures.SourceManifestSha256);

        WriteCityGenSidecar(
            sidecarPath,
            areaSquareMeters: 20_001,
            eastLongitude: 106.94,
            includePlanFeatures: false);
        CityGenProjectSiteReconciliationResult removed =
            CityGenProjectSiteReconciler.Reconcile(project);

        Assert.True(removed.Changed);
        Assert.Empty(project.SiteContext.PlanFeatures.Roads);
        Assert.Empty(project.SiteContext.PlanFeatures.Buildings);
        Assert.Equal("planned-citygen-source", project.SiteContext.PlanFeatures.SourceId);
    }

    [Fact]
    public void CityGenProjectSiteReconciler_ReimportsChangedSidecarByContentHash()
    {
        string drawingPath = Path.Combine(workDirectory, "updated-plan.dwg");
        string sidecarPath = Path.Combine(workDirectory, "updated-plan.erks-citygen-site.json");
        File.WriteAllText(drawingPath, "test drawing placeholder");
        WriteCityGenSidecar(sidecarPath, areaSquareMeters: 10_000, eastLongitude: 106.90);

        ProjectWorkspace project = ProjectWorkspaceStore.Create("MAP-004", "Updated CityGen project");
        project.Sources.Add(new ProjectDesignSource
        {
            Id = "updated-citygen-source",
            Kind = DesignSourceKind.AutoCad,
            NativeDocumentPath = drawingPath,
        });

        CityGenProjectSiteReconciler.Reconcile(project);
        string originalHash = project.SiteContext.Boundary.SourceManifestSha256;
        WriteCityGenSidecar(sidecarPath, areaSquareMeters: 11_500, eastLongitude: 107.00);

        CityGenProjectSiteReconciliationResult updated =
            CityGenProjectSiteReconciler.Reconcile(project);

        Assert.True(updated.Changed);
        Assert.True(updated.Imported);
        Assert.Equal(11_500, project.SiteContext.Boundary.AreaSquareMeters);
        Assert.NotEqual(originalHash, project.SiteContext.Boundary.SourceManifestSha256);
        Assert.InRange(project.SiteContext.LocationScheme.CenterLongitude, 106.99, 107.01);
    }

    [Fact]
    public void CityGenProjectSiteReconciler_PreservesStudioMapCompositionWhenGeometryChanges()
    {
        string drawingPath = Path.Combine(workDirectory, "persistent-map.dwg");
        string sidecarPath = Path.Combine(workDirectory, "persistent-map.erks-citygen-site.json");
        File.WriteAllText(drawingPath, "test drawing placeholder");
        WriteCityGenSidecar(sidecarPath, areaSquareMeters: 10_000, eastLongitude: 106.90);

        ProjectWorkspace project = ProjectWorkspaceStore.Create("MAP-PERSIST", "Persistent map composition");
        project.Sources.Add(new ProjectDesignSource
        {
            Id = "persistent-citygen-source",
            Kind = DesignSourceKind.CityGen,
            NativeDocumentPath = drawingPath,
        });
        CityGenProjectSiteReconciler.Reconcile(project);

        DateTimeOffset savedAt = DateTimeOffset.Parse("2026-07-22T13:00:00Z");
        project.SiteContext.LocationScheme = new ProjectMapViewport
        {
            Kind = ProjectMapViewportKinds.LocationScheme,
            ProviderId = ProjectMapProviderIds.OpenTopoMap,
            CenterLatitude = 47.92,
            CenterLongitude = 106.93,
            Zoom = 14,
            DetailZoom = 16,
            Bearing = 7,
            SnapshotRelativePath = "assets/site-context/location-scheme.png",
            SnapshotSha256 = "location-hash",
            SnapshotPixelWidth = 2400,
            SnapshotPixelHeight = 1600,
            Attribution = "Saved location map",
            UpdatedAtUtc = savedAt,
        };
        project.SiteContext.SurroundingsOverview = new ProjectMapViewport
        {
            Kind = ProjectMapViewportKinds.SurroundingsOverview,
            ProviderId = ProjectMapProviderIds.OpenStreetMap,
            CenterLatitude = 47.91,
            CenterLongitude = 106.92,
            Zoom = 11,
            DetailZoom = 12,
            SnapshotRelativePath = "assets/site-context/surroundings-overview.png",
            SnapshotSha256 = "overview-hash",
            SnapshotPixelWidth = 2400,
            SnapshotPixelHeight = 1600,
            Attribution = "Saved surroundings map",
            UpdatedAtUtc = savedAt,
        };

        ProjectMapViewport savedLocation = project.SiteContext.LocationScheme.Clone();
        ProjectMapViewport savedOverview = project.SiteContext.SurroundingsOverview.Clone();
        WriteCityGenSidecar(
            sidecarPath,
            areaSquareMeters: 11_500,
            eastLongitude: 107.00,
            includePlanFeatures: true);

        CityGenProjectSiteReconciliationResult updated =
            CityGenProjectSiteReconciler.Reconcile(project);

        Assert.True(updated.Changed);
        Assert.Equal(11_500, project.SiteContext.Boundary.AreaSquareMeters);
        Assert.Single(project.SiteContext.PlanFeatures.Roads);
        Assert.Single(project.SiteContext.PlanFeatures.Buildings);
        AssertViewportCompositionEqual(savedLocation, project.SiteContext.LocationScheme);
        AssertViewportCompositionEqual(savedOverview, project.SiteContext.SurroundingsOverview);
    }

    [Fact]
    public void CityGenProjectSiteReconciler_KeepsSiteContextWhileAnotherSourceCouldStillSupplyOne()
    {
        // Two sources: the CityGen one supplies the boundary; an ordinary
        // AutoCAD drawing with no sidecar is also registered. Removing the
        // CityGen source must NOT clear the site context, because the other
        // source could still supply a manifest and the clearing rule keys on
        // "no source could", not "none did". Boundary.SourceId keeps pointing
        // at the removed source - that is the deliberate, data-preserving
        // choice: an unmounted drive and a removed source look the same from
        // here, and clearing deletes the only way back. Pinned so a change to
        // the multi-source case is a decision, not an accident.
        string cityGenDrawing = Path.Combine(workDirectory, "multi-citygen.dwg");
        string cityGenSidecar = Path.Combine(workDirectory, "multi-citygen.erks-citygen-site.json");
        string plainDrawing = Path.Combine(workDirectory, "multi-plain.dwg");
        File.WriteAllText(cityGenDrawing, "test drawing placeholder");
        File.WriteAllText(plainDrawing, "test drawing placeholder");
        WriteCityGenSidecar(cityGenSidecar, areaSquareMeters: 9_000, eastLongitude: 106.92);

        ProjectWorkspace project = ProjectWorkspaceStore.Create("MAP-MULTI", "Two sources");
        var cityGen = new ProjectDesignSource
        {
            Id = "multi-citygen",
            Kind = DesignSourceKind.CityGen,
            NativeDocumentPath = cityGenDrawing,
        };
        var plain = new ProjectDesignSource
        {
            Id = "multi-plain",
            Kind = DesignSourceKind.AutoCad,
            NativeDocumentPath = plainDrawing,
        };
        project.Sources.Add(cityGen);
        project.Sources.Add(plain);

        Assert.True(CityGenProjectSiteReconciler.Reconcile(project).Imported);
        Assert.Equal("multi-citygen", project.SiteContext.Boundary.SourceId);

        project.Sources.Remove(cityGen);
        CityGenProjectSiteReconciliationResult afterRemoval =
            CityGenProjectSiteReconciler.Reconcile(project);

        Assert.False(afterRemoval.Changed);
        Assert.True(project.SiteContext.Boundary.HasGeometry);
        Assert.Equal("multi-citygen", project.SiteContext.Boundary.SourceId);

        // And the control: with the last candidate gone too, it clears.
        project.Sources.Remove(plain);
        Assert.True(CityGenProjectSiteReconciler.Reconcile(project).Changed);
        Assert.False(project.SiteContext.Boundary.HasGeometry);
    }

    [Fact]
    public void CityGenProjectSiteReconciler_ClearsSiteContextWhenLinkedSourceIsRemoved()
    {
        string drawingPath = Path.Combine(workDirectory, "source-to-remove.dwg");
        string sidecarPath = Path.Combine(workDirectory, "source-to-remove.erks-citygen-site.json");
        File.WriteAllText(drawingPath, "test drawing placeholder");
        WriteCityGenSidecar(sidecarPath, areaSquareMeters: 15_000, eastLongitude: 106.92, includePlanFeatures: true);

        ProjectWorkspace project = ProjectWorkspaceStore.Create("MAP-REMOVE", "Remove source project");
        var source = new ProjectDesignSource
        {
            Id = "source-to-remove",
            Kind = DesignSourceKind.CityGen,
            NativeDocumentPath = drawingPath,
        };
        project.Sources.Add(source);

        CityGenProjectSiteReconciliationResult imported =
            CityGenProjectSiteReconciler.Reconcile(project);
        Assert.True(imported.Changed);
        Assert.True(imported.Imported);
        Assert.True(project.SiteContext.Boundary.HasGeometry);
        Assert.True(project.SiteContext.PlanFeatures.HasGeometry);
        Assert.Equal("source-to-remove", project.SiteContext.Boundary.SourceId);

        project.Sources.Remove(source);
        CityGenProjectSiteReconciliationResult cleared =
            CityGenProjectSiteReconciler.Reconcile(project);

        Assert.True(cleared.Changed);
        Assert.False(cleared.Imported);
        Assert.False(project.SiteContext.Boundary.HasGeometry);
        Assert.False(project.SiteContext.PlanFeatures.HasGeometry);
        Assert.Empty(project.SiteContext.Boundary.SourceId);
        Assert.False(project.SiteContext.LocationScheme.HasSnapshot);
        Assert.False(project.SiteContext.SurroundingsOverview.HasSnapshot);
    }

    [Fact]
    public void CityGenProjectSiteReconciler_ClearsLockedSiteContextWhenSourceIsRemoved()
    {
        string drawingPath = Path.Combine(workDirectory, "canonical-to-remove.dwg");
        string sidecarPath = Path.Combine(workDirectory, "canonical-to-remove.erks-citygen-site.json");
        File.WriteAllText(drawingPath, "canonical placeholder");
        WriteCityGenSidecar(sidecarPath, areaSquareMeters: 12_000, eastLongitude: 106.91);

        ProjectWorkspace project = ProjectWorkspaceStore.Create("MAP-LOCKED-REMOVE", "Locked source remove");
        ProjectDesignSource source = AddCloudSource(
            project,
            "canonical-source-1",
            drawingPath,
            "shared-general-plan",
            "architect-a@erks.local");
        project.Cloud.SharedSources.Add(new ProjectCloudSourceReference
        {
            SourceKey = "shared-general-plan",
            RegisteredBy = "architect-a@erks.local",
            OwnerEmail = "architect-a@erks.local",
            Status = "Registered",
        });
        project.Cloud.SharedAlbumComponents.Add(new ProjectCloudAlbumComponentReference
        {
            Code = ProjectCloudSyncMetadata.SiteContextComponentCode,
            SourceKey = "shared-general-plan",
            OwnerEmail = "architect-a@erks.local",
            ComponentKind = ProjectSiteContextEditingPolicy.SiteContextComponentKind,
        });

        CityGenProjectSiteReconciliationResult imported =
            CityGenProjectSiteReconciler.Reconcile(project);
        Assert.True(imported.Changed);
        Assert.True(project.SiteContext.Boundary.HasGeometry);

        project.Sources.Remove(source);
        CityGenProjectSiteReconciliationResult cleared =
            CityGenProjectSiteReconciler.Reconcile(project);

        Assert.True(cleared.Changed);
        Assert.False(cleared.Imported);
        Assert.False(project.SiteContext.Boundary.HasGeometry);
        Assert.False(project.SiteContext.LocationScheme.HasSnapshot);
        Assert.False(project.SiteContext.SurroundingsOverview.HasSnapshot);
    }

    [Fact]
    public void PdfBuild_IncludesStudioGeneratedSiteContextPageWithoutSnapshots()
    {
        string outputPath = Path.Combine(workDirectory, "site-context.pdf");
        var project = new AlbumProject
        {
            ProjectId = "project-map",
            Name = "Map project",
            Album = BuildingArchitectureConceptAlbumTemplate.CreateDefinition("Map album"),
            SiteContext = new ProjectSiteContextMap { OwnerProjectId = "project-map" },
            ProjectFolder = workDirectory,
        };

        AlbumBuildResult result = new AlbumBuilder(new PdfSharpAlbumWriter())
            .Build(project, new SheetLibrary(), outputPath);

        Assert.Equal(5, result.PageCount);
        Assert.Contains(result.Components, component =>
            component.Code == ProjectCloudSyncMetadata.SiteContextComponentCode);
        using var document = PdfReader.Open(outputPath, PdfDocumentOpenMode.Import);
        Assert.Equal(5, document.PageCount);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(workDirectory, recursive: true);
        }
        catch
        {
        }
    }

    [Fact]
    public void RemovingTheSourceAlsoClearsTheHandPlacedMapWork()
    {
        // Confirmed with the user on 2026-09-03: "устгана. байршлын схем
        // орчны тойм цэв цэвэрхэн дараагийн эх үүсвэр болон эрх бүхий
        // гишүүнийг хүлээнэ."
        //
        // The landmarks and the measurements are the user's own work, made in
        // Studio's map editor and not derived from CityGen, so it was worth
        // asking before throwing them away. The answer is that both maps go
        // fully blank: there is no half-cleared state, only a complete one or
        // a complete source.
        //
        // Pinned because a later reader will notice the same thing I did -
        // that this deletes work CityGen never supplied - and the comment
        // alone would not tell them it was asked and answered.
        string drawingPath = Path.Combine(workDirectory, "map-work.dwg");
        string sidecarPath = Path.Combine(workDirectory, "map-work.erks-citygen-site.json");
        File.WriteAllText(drawingPath, "test drawing placeholder");
        WriteCityGenSidecar(sidecarPath, areaSquareMeters: 11_000, eastLongitude: 106.92);

        ProjectWorkspace project = ProjectWorkspaceStore.Create("MAP-WORK", "Hand-placed map work");
        var source = new ProjectDesignSource
        {
            Id = "citygen-map-work",
            Kind = DesignSourceKind.CityGen,
            NativeDocumentPath = drawingPath,
        };
        project.Sources.Add(source);
        Assert.True(CityGenProjectSiteReconciler.Reconcile(project).Imported);

        project.SiteContext.LocationScheme.Landmarks.Add(new ProjectMapLandmark
        {
            Id = "school",
            Number = 1,
            Name = "Сургууль",
            Coordinate = new ProjectGeoCoordinate { Longitude = 106.92, Latitude = 47.92 },
        });
        project.SiteContext.LocationScheme.Bearing = 42d;
        project.SiteContext.SurroundingsOverview.Landmarks.Add(new ProjectMapLandmark
        {
            Id = "market",
            Number = 1,
            Name = "Зах",
            Coordinate = new ProjectGeoCoordinate { Longitude = 106.93, Latitude = 47.93 },
        });

        project.Sources.Remove(source);
        Assert.True(CityGenProjectSiteReconciler.Reconcile(project).Changed);

        Assert.Empty(project.SiteContext.LocationScheme.Landmarks);
        Assert.Empty(project.SiteContext.LocationScheme.DistanceMeasures);
        Assert.Empty(project.SiteContext.LocationScheme.RadiusMeasures);
        Assert.Empty(project.SiteContext.SurroundingsOverview.Landmarks);
        Assert.Equal(0d, project.SiteContext.LocationScheme.Bearing);
    }

    [Fact]
    public void CityGenProjectSiteReconciler_KeepsSiteContextWhenTheManifestIsMerelyMissing()
    {
        // A source that is still registered is not a source that was removed.
        // Its manifest can be absent for reasons that have nothing to do with
        // the user's intent - the drawing sits on a drive that is not mounted,
        // CityGen is part-way through rewriting it, the file was moved. Reading
        // that as "the source is gone" throws away the boundary, the plan
        // features and the map the user built, and the snapshots on disk go
        // with them, which is the one state nothing can recover from.
        string drawingPath = Path.Combine(workDirectory, "manifest-missing.dwg");
        string sidecarPath = Path.Combine(workDirectory, "manifest-missing.erks-citygen-site.json");
        File.WriteAllText(drawingPath, "test drawing placeholder");
        WriteCityGenSidecar(sidecarPath, areaSquareMeters: 9_000, eastLongitude: 106.93);

        ProjectWorkspace project = ProjectWorkspaceStore.Create("MAP-GONE", "Manifest missing");
        project.Sources.Add(new ProjectDesignSource
        {
            Id = "still-registered",
            Kind = DesignSourceKind.CityGen,
            NativeDocumentPath = drawingPath,
        });

        Assert.True(CityGenProjectSiteReconciler.Reconcile(project).Imported);
        Assert.True(project.SiteContext.Boundary.HasGeometry);

        File.Delete(sidecarPath);
        CityGenProjectSiteReconciliationResult second =
            CityGenProjectSiteReconciler.Reconcile(project);

        Assert.False(second.Changed);
        Assert.True(project.SiteContext.Boundary.HasGeometry);
        Assert.Equal("still-registered", project.SiteContext.Boundary.SourceId);
    }

    [Fact]
    public void CityGenProjectSiteReconciler_KeepsSiteContextWhenTheManifestCannotBeRead()
    {
        // The same, one step worse: the file is there and unreadable. The read
        // failure is already counted, and counting it while clearing anyway
        // means the count never reaches anyone.
        string drawingPath = Path.Combine(workDirectory, "manifest-broken.dwg");
        string sidecarPath = Path.Combine(workDirectory, "manifest-broken.erks-citygen-site.json");
        File.WriteAllText(drawingPath, "test drawing placeholder");
        WriteCityGenSidecar(sidecarPath, areaSquareMeters: 9_500, eastLongitude: 106.94);

        ProjectWorkspace project = ProjectWorkspaceStore.Create("MAP-BROKEN", "Manifest unreadable");
        project.Sources.Add(new ProjectDesignSource
        {
            Id = "still-registered",
            Kind = DesignSourceKind.CityGen,
            NativeDocumentPath = drawingPath,
        });

        Assert.True(CityGenProjectSiteReconciler.Reconcile(project).Imported);

        File.WriteAllText(sidecarPath, "{ this is not json");
        CityGenProjectSiteReconciliationResult second =
            CityGenProjectSiteReconciler.Reconcile(project);

        Assert.True(second.ErrorCount > 0);
        Assert.False(second.Changed);
        Assert.True(project.SiteContext.Boundary.HasGeometry);
    }

    private static void WriteCityGenSidecar(
        string path,
        double areaSquareMeters,
        double eastLongitude,
        bool includePlanFeatures = false)
    {
        string planFeatures = includePlanFeatures
            ? $$"""
              ,
              "planFeatures": {
                "roads": [
                  {
                    "id": "ROAD-01",
                    "name": "Main axis",
                    "geometry": {
                      "type": "LineString",
                      "coordinates": [
                        [{{eastLongitude - 0.009}}, 47.901],
                        [{{eastLongitude - 0.005}}, 47.905],
                        [{{eastLongitude - 0.001}}, 47.909]
                      ]
                    }
                  }
                ],
                "buildings": [
                  {
                    "id": "BUILDING-01",
                    "number": "B-01",
                    "name": "Office",
                    "buildingType": "Office",
                    "geometry": {
                      "type": "Polygon",
                      "coordinates": [[
                        [{{eastLongitude - 0.008}}, 47.902],
                        [{{eastLongitude - 0.006}}, 47.902],
                        [{{eastLongitude - 0.006}}, 47.904],
                        [{{eastLongitude - 0.008}}, 47.904],
                        [{{eastLongitude - 0.008}}, 47.902]
                      ]]
                    }
                  }
                ]
              }
              """
            : "";
        string json = $$"""
        {
          "schema": "erks.citygen.project-site",
          "schemaVersion": 1,
          "sourceDocument": {
            "name": "general-plan.dwg",
            "polylineHandle": "A12",
            "layerName": "PROJECT-LAND"
          },
          "sourceCrs": {
            "authority": "EPSG",
            "epsg": 32648,
            "name": "UTM84-48N",
            "coordinateOrder": "Easting,Northing",
            "unit": "metre"
          },
          "geometry": {
            "type": "Polygon",
            "coordinates": [[
              [{{eastLongitude - 0.01}}, 47.90],
              [{{eastLongitude}}, 47.90],
              [{{eastLongitude}}, 47.91],
              [{{eastLongitude - 0.01}}, 47.91],
              [{{eastLongitude - 0.01}}, 47.90]
            ]]
          },
          "areaSquareMeters": {{areaSquareMeters}},
          "coordinateMode": "direct-utm",
          "updatedAtUtc": "2026-07-22T12:00:00Z"{{planFeatures}}
        }
        """;
        File.WriteAllText(path, json);
    }

    [Fact]
    public void SiteContextEditingPolicy_RefusesAPersonOnASeatOwnedGeneralPlan()
    {
        // A bot seat owns the general plan. The person-shaped fields on that
        // row are empty by SRV's design, and the owner chain here ended at the
        // email stored in the LOCAL file - this machine's own user - so the
        // gate compared that against the current user, found them equal, and
        // opened the site scheme for editing. The local file is left carrying
        // the architect's email on purpose: it is what made the leak silent.
        ProjectWorkspace project = CloudProjectWithSiteBoundary(
            "site-source",
            "general-plan",
            "architect-a@erks.local");
        project.Cloud.SharedSources.Add(new ProjectCloudSourceReference
        {
            SourceId = "cloud-source-a",
            SourceKey = "general-plan",
            SourceOwnerKind = "Bot",
            SourceOwnerRef = "bot_7f3a91c4e85b4d2f",
            RegisteredBy = "",
            CustodianEmail = "",
            OwnerEmail = "",
            Status = "Registered",
        });
        project.Cloud.SharedAlbumComponents.Add(new ProjectCloudAlbumComponentReference
        {
            Code = ProjectCloudSyncMetadata.SiteContextComponentCode,
            SourceKey = "general-plan",
            OwnerEmail = "architect-a@erks.local",
            ComponentKind = ProjectSiteContextEditingPolicy.SiteContextComponentKind,
        });

        ProjectSiteContextEditAuthority architect =
            ProjectSiteContextEditingPolicy.Resolve(project, "architect-a@erks.local");

        Assert.False(architect.CanEdit);
        Assert.Contains("бот суудал", architect.Message);
        // The lock must not name a person for a seat's source either - that
        // string is read back as "the owner" elsewhere.
        ProjectSiteContextSourceLock? sourceLock =
            ProjectSiteContextEditingPolicy.ResolveCanonicalSourceLock(project);
        Assert.NotNull(sourceLock);
        Assert.Equal("", sourceLock!.OwnerEmail);
        Assert.Equal("", sourceLock.SourceOwnerEmail);
    }

    private static ProjectWorkspace CloudProjectWithSiteBoundary(
        string sourceId,
        string sourceKey,
        string sourceOwnerEmail)
    {
        ProjectWorkspace project = ProjectWorkspaceStore.Create(
            "MAP-CLOUD",
            "Cloud site context");
        project.Cloud.Origin = ProjectOrigins.Cloud;
        project.Cloud.ServerProjectId = "cloud-project";
        ProjectDesignSource source = new()
        {
            Id = sourceId,
            Kind = DesignSourceKind.CityGen,
            NativeDocumentPath = "general-plan.dwg",
        };
        project.Sources.Add(source);
        ProjectCloudSyncMetadata.BindToCloudSource(project, source, sourceKey);
        ProjectCloudSyncMetadata.BindCloudOwner(source, sourceOwnerEmail);
        project.SiteContext.Boundary = SiteBoundary(sourceId, 10_000);
        return project;
    }

    private static ProjectDesignSource AddCloudSource(
        ProjectWorkspace project,
        string sourceId,
        string drawingPath,
        string sourceKey,
        string sourceOwnerEmail)
    {
        var source = new ProjectDesignSource
        {
            Id = sourceId,
            Kind = DesignSourceKind.CityGen,
            NativeDocumentPath = drawingPath,
        };
        project.Sources.Add(source);
        ProjectCloudSyncMetadata.BindToCloudSource(project, source, sourceKey);
        ProjectCloudSyncMetadata.BindCloudOwner(source, sourceOwnerEmail);
        return source;
    }

    private static ProjectSiteBoundary SiteBoundary(string sourceId, double areaSquareMeters) => new()
    {
        SourceId = sourceId,
        AreaSquareMeters = areaSquareMeters,
        Ring =
        [
            new ProjectGeoCoordinate { Longitude = 106.90, Latitude = 47.90 },
            new ProjectGeoCoordinate { Longitude = 106.91, Latitude = 47.90 },
            new ProjectGeoCoordinate { Longitude = 106.91, Latitude = 47.91 },
            new ProjectGeoCoordinate { Longitude = 106.90, Latitude = 47.90 },
        ],
    };

    private static void AssertViewportCompositionEqual(
        ProjectMapViewport expected,
        ProjectMapViewport actual)
    {
        Assert.Equal(expected.ProviderId, actual.ProviderId);
        Assert.Equal(expected.CenterLatitude, actual.CenterLatitude);
        Assert.Equal(expected.CenterLongitude, actual.CenterLongitude);
        Assert.Equal(expected.Zoom, actual.Zoom);
        Assert.Equal(expected.DetailZoom, actual.DetailZoom);
        Assert.Equal(expected.Bearing, actual.Bearing);
        Assert.Equal(expected.SnapshotRelativePath, actual.SnapshotRelativePath);
        Assert.Equal(expected.SnapshotSha256, actual.SnapshotSha256);
        Assert.Equal(expected.SnapshotPixelWidth, actual.SnapshotPixelWidth);
        Assert.Equal(expected.SnapshotPixelHeight, actual.SnapshotPixelHeight);
        Assert.Equal(expected.Attribution, actual.Attribution);
        Assert.Equal(expected.UpdatedAtUtc, actual.UpdatedAtUtc);
    }
}
