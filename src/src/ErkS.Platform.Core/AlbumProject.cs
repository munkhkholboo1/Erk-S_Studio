namespace ErkS.Platform.Core;

/// <summary>
/// Root document of Erk-S Platform: one album project bundles sheets coming
/// from many design files (AutoCAD, Revit, ...) into a single publishable
/// PDF album. Saved as a JSON ".erksalbum" file.
/// </summary>
public sealed class AlbumProject
{
    /// <summary>
    /// 🔴 RAISED WHEN AN OLDER READER WOULD MISREAD THE FILE - NOT WHEN THE
    /// SCHEMA GROWS. Adding a field does not raise it: a reader skips what it does
    /// not know, so an absent key arrives as empty and that is correct. Changing
    /// what an EXISTING field MEANS does raise it, and PFA/PFR are told first.
    ///
    /// 🔴 AND THE NUMBER IS A MESSAGE TO OTHER PRODUCTS, NOT TO THIS ONE. The
    /// check is one-sided - a file NEWER than supported is refused, an older one
    /// always loads - so raising it changes nothing about how Studio reads. What it
    /// does is make AutoCAD and Revit, each holding its own
    /// SupportedProjectFormatVersion, refuse the file outright.
    ///
    /// The reasoning, the three separate numbers and the notification duty:
    /// docs/PROJECT-FILE-READER-CONTRACT.md.
    /// </summary>
    public const int CurrentFormatVersion = 2;
    public const string FileExtension = ".erksalbum";

    public int FormatVersion { get; set; } = CurrentFormatVersion;

    /// <summary>
    /// Local workspace identity used to keep project-owned sources isolated.
    /// Empty is retained only for legacy standalone .erksalbum documents.
    /// </summary>
    public string ProjectId { get; set; } = "";

    public string Name { get; set; } = "New project";

    /// <summary>Project code stamped on covers and used for publishing, e.g. "ERKS-2026-014".</summary>
    public string Code { get; set; } = "";

    /// <summary>
    /// The official ciphers printed in the working-drawing corner table, and the
    /// date printed on the sheet. All three are ENTERED by a person and copied
    /// here unchanged - the corner table drew their labels with nothing beside
    /// them until 2026-09-06, on this side and in Revit alike.
    ///
    /// Empty means not entered, and the cell stays empty. Nothing derives them:
    /// a cipher is issued outside Studio, and a date taken from the clock at
    /// draw time would change every time the album was rebuilt.
    /// </summary>
    public string GeneralDesignCipher { get; set; } = "";

    public string TechnicalDesignCipher { get; set; } = "";

    public DateTimeOffset? SheetDateUtc { get; set; }

    public string Description { get; set; } = "";

    /// <summary>
    /// Optional Cloud ERA link fields. They are nullable/empty-safe so old
    /// ".erksalbum" files remain valid and keep loading as local-only projects.
    /// </summary>
    public string ServerProjectId { get; set; } = "";

    public string ServerUrl { get; set; } = "";

    public string CloudProjectCode { get; set; } = "";

    public string ClientName { get; set; } = "";

    public string PlanningAuthorityName { get; set; } = "";

    public string DesignOrganizationName { get; set; } = "";

    public string CloudStatus { get; set; } = "";

    /// <summary>
    /// Which corner title block this album's sheets carry. Empty means the
    /// template decides, which is what every album built before the choice
    /// existed must keep doing.
    /// </summary>
    public string CornerTableStyle { get; set; } = AlbumCornerTableStyles.TemplateDecides;

    /// <summary>Which concept-album cover to print. Blank keeps the current one.</summary>
    public string ConceptCoverStyle { get; set; } = AlbumConceptCoverStyles.TemplateDecides;

    public ProjectInitiationBasis InitiationBasis { get; set; } = new();

    public PlanningTaskInformation PlanningTask { get; set; } = new();

    public ProjectApprovalWorkflow ApprovalWorkflow { get; set; } = new();

    /// <summary>
    /// Company information used for covers and (later) corner tables. This is
    /// the single source of truth - the AutoCAD/Revit plugins will stop
    /// drawing their own corner tables.
    /// </summary>
    public CompanyProfile Company { get; set; } = new();

    public List<ProjectParticipant> Participants { get; set; } = [];

    public List<ProjectStage> Stages { get; set; } = [];

    public List<ProjectWorkPackage> WorkPackages { get; set; } = [];

    public List<ProjectDocumentRecord> Documents { get; set; } = [];

    /// <summary>Folders watched for incoming sheet packages.</summary>
    public List<string> SourceFolders { get; set; } = [];

    /// <summary>
    /// Structured design sources. SourceFolders is retained as the version 1
    /// compatibility surface; new projects should use this registry.
    /// </summary>
    public List<ProjectDesignSource> DesignSources { get; set; } = [];

    /// <summary>
    /// Building composition copied from the parent Studio project for album
    /// sequencing. Optional so legacy standalone albums keep loading.
    /// </summary>
    public List<ProjectBuildingGroup> BuildingGroups { get; set; } = [];

    public Dictionary<string, string> SheetBuildingAssignments { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Project-owned images composed into the concept album's visualization pages.</summary>
    public ProjectVisualizationSource Visualizations { get; set; } = new();

    /// <summary>Studio-owned map extents and compact snapshots for the site context page.</summary>
    public ProjectSiteContextMap SiteContext { get; set; } = new();

    public AlbumDefinition Album { get; set; } = new();

    /// <summary>Where composed album PDFs are written.</summary>
    public string OutputFolder { get; set; } = "";

    /// <summary>
    /// Runtime-only root used to resolve project-relative foundation assets.
    /// It is deliberately excluded from .erksalbum serialization.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string ProjectFolder { get; set; } = "";
}

public sealed class CompanyProfile
{
    /// <summary>Cloud ERA organization identity. Empty for legacy/local profiles.</summary>
    public string OrganizationId { get; set; } = "";
    public string Name { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string ShortName { get; set; } = "";
    public string RegistrationNumber { get; set; } = "";
    public string LegalEntityType { get; set; } = "";
    public string LegalForm { get; set; } = "";
    public List<string> ActivityDirections { get; set; } = [];
    public DateTimeOffset? RegisteredAtUtc { get; set; }
    public string OfficialRepresentativeName { get; set; } = "";
    public string RegistrySource { get; set; } = "SelfDeclared";
    public string RegistrySourceUrl { get; set; } = "https://opendata.burtgel.gov.mn/les";
    public DateTimeOffset? RegistryCheckedAtUtc { get; set; }
    public string OrganizationType { get; set; } = "DesignCompany";
    public string Status { get; set; } = "";
    public string VerificationStatus { get; set; } = "";
    public string RegisteredCity { get; set; } = "";
    public string Address { get; set; } = "";
    public string Phone { get; set; } = "";
    public List<string> PhoneNumbers { get; set; } = [];
    public string Email { get; set; } = "";
    public string WebSite { get; set; } = "";
    public string LicenseScope { get; set; } = "";
    public string LicenseNumber { get; set; } = "";
    public string DirectorTitle { get; set; } = "";
    public string DirectorName { get; set; } = "";
    public string DesignRepresentativeTitle { get; set; } = "";
    public string DesignRepresentativeName { get; set; } = "";

    /// <summary>
    /// Whether this device actually knows who the chief architect is.
    ///
    /// Every profile written before the director and the architect were told
    /// apart holds the director's name in both fields. Those two fields being
    /// equal is not evidence of anything - one person can genuinely hold both
    /// roles in a small company - so the residue cannot be recognised by
    /// comparing them. What distinguishes it is where the value came from.
    ///
    /// False means "this device has never been told" and the architect must
    /// not be sent to the server: doing so would file every director as their
    /// own company's chief architect. It turns true when the value arrives
    /// from a server that separates the two, or when someone appoints an
    /// architect in the editor.
    /// </summary>
    public bool DesignRepresentativeKnown { get; set; }

    public string LogoPath { get; set; } = "";
    /// <summary>User-facing source name; LogoPath may be content-addressed.</summary>
    public string LogoOriginalFileName { get; set; } = "";

    /// <summary>Logo zoom relative to a centered contain fit.</summary>
    public double LogoScale { get; set; } = 1d;

    /// <summary>Horizontal logo offset normalized to the target frame (-1..1).</summary>
    public double LogoOffsetX { get; set; }

    /// <summary>Vertical logo offset normalized to the target frame (-1..1).</summary>
    public double LogoOffsetY { get; set; }

    /// <summary>Organization registration certificate scans/PDFs.</summary>
    public List<ProjectFileReference> RegistrationCertificateDocuments { get; set; } = [];

    /// <summary>Design-service license scans/PDFs.</summary>
    public List<ProjectFileReference> DesignLicenseDocuments { get; set; } = [];

    public DateTimeOffset? UpdatedAtUtc { get; set; }
    public List<CompanySigner> Signers { get; set; } = [];

    public void Normalize()
    {
        PhoneNumbers ??= [];
        ActivityDirections ??= [];
        Signers ??= [];
        RegistrationCertificateDocuments ??= [];
        DesignLicenseDocuments ??= [];
        PhoneNumbers = PhoneNumbers
            .Select(value => (value ?? "").Trim())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (PhoneNumbers.Count == 0 && !string.IsNullOrWhiteSpace(Phone))
        {
            PhoneNumbers.Add(Phone.Trim());
        }
        Phone = PhoneNumbers.FirstOrDefault() ?? Phone.Trim();
        ActivityDirections = ActivityDirections
            .Select(value => (value ?? "").Trim())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        // The director and the design representative are two people: the
        // company's own officer, and the chief architect appointed to a
        // project. They were kept identical here for as long as one value was
        // written into both slots, and that mirroring is what made an
        // appointed architect overwrite the director's name.
        //
        // The director keeps a fallback because snapshots written before the
        // split hold the director in both slots. The design representative
        // gets none: copying the director into it is an automatic
        // appointment, and nobody appointed is a real answer.
        if (string.IsNullOrWhiteSpace(DirectorTitle))
            DirectorTitle = DesignRepresentativeTitle;
        if (string.IsNullOrWhiteSpace(DirectorName))
            DirectorName = DesignRepresentativeName;
        RegistrySource = string.IsNullOrWhiteSpace(RegistrySource) ? "SelfDeclared" : RegistrySource.Trim();
        RegistrySourceUrl = string.IsNullOrWhiteSpace(RegistrySourceUrl)
            ? "https://opendata.burtgel.gov.mn/les"
            : RegistrySourceUrl.Trim();
        LogoScale = double.IsFinite(LogoScale) ? Math.Clamp(LogoScale, 0.25d, 4d) : 1d;
        LogoOffsetX = double.IsFinite(LogoOffsetX) ? Math.Clamp(LogoOffsetX, -1d, 1d) : 0d;
        LogoOffsetY = double.IsFinite(LogoOffsetY) ? Math.Clamp(LogoOffsetY, -1d, 1d) : 0d;
        LogoOriginalFileName = LogoOriginalFileName?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(DisplayName))
        {
            DisplayName = string.IsNullOrWhiteSpace(ShortName) ? Name : ShortName;
        }
    }

    public CompanyProfile Clone()
    {
        Normalize();
        return new CompanyProfile
        {
            OrganizationId = OrganizationId,
            Name = Name,
            DisplayName = DisplayName,
            ShortName = ShortName,
            RegistrationNumber = RegistrationNumber,
            LegalEntityType = LegalEntityType,
            LegalForm = LegalForm,
            ActivityDirections = [.. (ActivityDirections ?? [])],
            RegisteredAtUtc = RegisteredAtUtc,
            OfficialRepresentativeName = OfficialRepresentativeName,
            RegistrySource = RegistrySource,
            RegistrySourceUrl = RegistrySourceUrl,
            RegistryCheckedAtUtc = RegistryCheckedAtUtc,
            OrganizationType = OrganizationType,
            Status = Status,
            VerificationStatus = VerificationStatus,
            RegisteredCity = RegisteredCity,
            Address = Address,
            Phone = Phone,
            PhoneNumbers = [.. PhoneNumbers],
            Email = Email,
            WebSite = WebSite,
            LicenseScope = LicenseScope,
            LicenseNumber = LicenseNumber,
            DirectorTitle = DirectorTitle,
            DirectorName = DirectorName,
            DesignRepresentativeTitle = DesignRepresentativeTitle,
            DesignRepresentativeName = DesignRepresentativeName,
            DesignRepresentativeKnown = DesignRepresentativeKnown,
            LogoPath = LogoPath,
            LogoOriginalFileName = LogoOriginalFileName,
            LogoScale = LogoScale,
            LogoOffsetX = LogoOffsetX,
            LogoOffsetY = LogoOffsetY,
            RegistrationCertificateDocuments = RegistrationCertificateDocuments
                .Select(document => document.Clone())
                .ToList(),
            DesignLicenseDocuments = DesignLicenseDocuments
                .Select(document => document.Clone())
                .ToList(),
            UpdatedAtUtc = UpdatedAtUtc,
            Signers = Signers.Select(item => new CompanySigner { Role = item.Role, FullName = item.FullName }).ToList(),
        };
    }
}

public sealed class CompanySigner
{
    /// <summary>Role label, e.g. "Захирал", "ТЗ", "Гүйцэтгэсэн".</summary>
    public string Role { get; set; } = "";
    public string FullName { get; set; } = "";
}

public sealed class ProjectParticipant
{
    /// <summary>Stable project-team participant identity. Empty only for legacy album files.</summary>
    public string ParticipantId { get; set; } = "";

    /// <summary>Registered profile surname/ovog. Optional for legacy album files.</summary>
    public string FamilyName { get; set; } = "";

    /// <summary>Registered profile given name/ner. Optional for legacy album files.</summary>
    public string GivenName { get; set; } = "";

    public string FullName { get; set; } = "";
    public string Role { get; set; } = "";
    public string Email { get; set; } = "";
}

public sealed class ProjectStage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Status { get; set; } = "";
    public string AssignedOrganizationName { get; set; } = "";
}

public sealed class ProjectWorkPackage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? StageId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Status { get; set; } = "";
    public string AssignedOrganizationName { get; set; } = "";
}

public sealed class ProjectDocumentRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? StageId { get; set; }
    public Guid? WorkPackageId { get; set; }
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public string Status { get; set; } = "";
    public string OwnerOrganizationName { get; set; } = "";
    public string LocalPath { get; set; } = "";
    public string ServerDocumentId { get; set; } = "";
    public int Version { get; set; } = 1;
}

public static class ProjectDocumentCategories
{
    public const string CompanyRegistrationCertificate = "CompanyRegistrationCertificate";
    public const string CompanyDesignLicense = "CompanyDesignLicense";
    public const string ApprovedPlanningTask = "ApprovedPlanningTask";
    /// <summary>A study a general plan is drawn from.</summary>
    public const string Research = "Research";
    /// <summary>Paperwork filed with a general plan.</summary>
    public const string Record = "Record";
    /// <summary>A file added straight to the project portfolio.</summary>
    public const string Portfolio = "Portfolio";
    /// <summary>A CityGen general-plan export a board draws from.</summary>
    public const string BoardPlan = "BoardPlan";
}

public sealed class AlbumDefinition
{
    public string Title { get; set; } = "Project album";

    /// <summary>
    /// The album's own title-block people - Архитектор / Гүйцэтгэсэн / Шалгасан
    /// set once for the whole album. A page without its own assignment for a
    /// role signs with this one, so a page that arrives later (a new source,
    /// a re-exported package) is never blank (owner, 2026-11-17: «нэрнүүд
    /// яагаад орохгүй байна вэ» - 57 new sheets came in after the names were
    /// set page by page).
    /// </summary>
    public List<AlbumPageRoleAssignment> DefaultRoleAssignments { get; set; } = [];

    /// <summary>
    /// Project-owned common format for pages generated by Studio. Received
    /// source sheets keep their own page format and placement settings.
    /// </summary>
    public PageFormatDefinition? GeneratedPageFormat { get; set; }

    /// <summary>
    /// The album's own format read from its sheets - the commonest sheet size - used for the pages
    /// Studio generates while <see cref="GeneratedPageFormat"/> is unchosen (owner, 2026-10-24:
    /// «альбумныхаа форматыг дагах ёстой. нүүр хуудас мөн адил A2 дээр хийгдэх ёстой»). Worked out
    /// on every build, never stored.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public PageFormatDefinition? InferredPageFormat { get; set; }

    /// <summary>
    /// The format Studio's own pages were last drawn on (its geometry hash). When the album's
    /// format moves - chosen or read from its sheets - every generated page is drawn again and
    /// goes with the next Sync (BN, 2026-10-24: the shared album kept its A3 cover because only
    /// changed components are re-sent, and nothing marked the cover changed).
    /// </summary>
    public string GeneratedFormatHash { get; set; } = "";

    /// <summary>
    /// Optional project-owned composition template. Empty keeps the legacy
    /// cover/contents/source-pages behavior unchanged.
    /// </summary>
    public string TemplateId { get; set; } = "";

    /// <summary>
    /// A landscape album: its general plan is the set itself, not four sheets of
    /// a building's concept. The pages of a general-plan source keep the order
    /// their program sent and are numbered on from Studio's own pages. Set from
    /// the project's type (<see cref="ProjectAlbumTemplateResolver"/>).
    /// </summary>
    public bool GeneralPlanIsTheSet { get; set; }

    public bool IncludeCover { get; set; } = true;

    public bool IncludeTableOfContents { get; set; } = true;

    public List<AlbumCompositionItem> Composition { get; set; } = [];

    public List<AlbumSection> Sections { get; set; } = [];

    /// <summary>
    /// Ordered page instances. When empty, version 1 behavior is preserved and
    /// every received sheet is merged as-is.
    /// </summary>
    public List<AlbumPageDefinition> Pages { get; set; } = [];

    /// <summary>
    /// The working drawings' explanatory note, composition and indicators,
    /// written into the source's 01 frames (see <see cref="WorkingDrawingFrontMatter"/>).
    /// </summary>
    public WorkingDrawingFrontMatter FrontMatter { get; set; } = new();
}

public sealed class AlbumCompositionItem : IAlbumPageRoleOwner
{
    public string Id { get; set; } = "";
    public int Order { get; set; }
    public string Number { get; set; } = "";
    public string Title { get; set; } = "";
    public string SectionTitle { get; set; } = "";

    /// <summary>
    /// The scale this slot is supposed to be drawn at, as the standard states
    /// it - "М1:1500". Empty where no scale is prescribed.
    ///
    /// It belongs to the slot rather than the page because it is a requirement
    /// of the set, not a property of whatever arrived: the drawing that comes
    /// back at the wrong scale is exactly the one nobody can catch without
    /// something to compare against.
    ///
    /// Nothing is refused over it. A slot with no prescribed scale and a page
    /// that does not state its own are both ordinary, and only a slot and a
    /// page that both speak and disagree are worth a word.
    /// </summary>
    public string Scale { get; set; } = "";

    public AlbumCompositionKind Kind { get; set; }
    public AlbumGeneratedPageKind GeneratedPageKind { get; set; }
    public bool Required { get; set; } = true;
    public bool AllowMultiple { get; set; }
    public List<string> MatchContentKinds { get; set; } = [];
    public List<string> MatchNameTerms { get; set; } = [];

    /// <summary>Per-page title-block people selected from the project team.</summary>
    public List<AlbumPageRoleAssignment> RoleAssignments { get; set; } = [];
}

public enum AlbumCompositionKind
{
    Generated,
    SourceSlot,
}

public enum AlbumGeneratedPageKind
{
    None,
    Cover,
    DesignOrganization,
    PlanningTask,
    SiteContext,
}

public sealed class AlbumSection
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Section title, e.g. "Архитектур", "Ерөнхий төлөвлөгөө".</summary>
    public string Title { get; set; } = "";

    /// <summary>
    /// Ordered sheet keys (<see cref="SheetRecord.Key"/>). The album is built
    /// section by section in this order.
    /// </summary>
    public List<string> SheetKeys { get; set; } = [];
}

public sealed class AlbumPageDefinition : IAlbumPageRoleOwner
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string SheetKey { get; set; } = "";

    /// <summary>Project-template slot filled by this source sheet.</summary>
    public string TemplateSlotId { get; set; } = "";

    /// <summary>
    /// The source sheet reserved the front-matter frames and so stands in the
    /// Studio component named by <see cref="TemplateSlotId"/> - the working
    /// drawings' 01. Decided from the delivered entry on every reconciliation
    /// (<see cref="WorkingDrawingFrontMatterSlot.Assign"/>).
    /// </summary>
    public bool FrontMatterOnSheet { get; set; }

    public Guid? SectionId { get; set; }

    public string PageFormatId { get; set; } = PageFormatCatalog.SourceAsIsId;

    /// <summary>
    /// Immutable inline format geometry captured from the source package.
    /// Optional so every existing album document remains readable.
    /// </summary>
    public PageFormatDefinition? PageFormatSnapshot { get; set; }

    /// <summary>
    /// Null means a legacy page that may adopt its first source format; true
    /// follows later source revisions; false preserves a user's manual choice.
    /// </summary>
    public bool? FollowSourceFormat { get; set; }

    public PagePlacementMode PlacementMode { get; set; } = PagePlacementMode.FitDrawingArea;

    public string NumberOverride { get; set; } = "";

    public string TitleOverride { get; set; } = "";

    /// <summary>
    /// Studio-owned semantic drawing scale printed in the title block. Null
    /// inherits source metadata; an empty value deliberately leaves the cell
    /// blank. This value never changes the source PDF geometry.
    /// </summary>
    public string? ScaleTextOverride { get; set; }

    /// <summary>
    /// Optional Studio-owned page classification. Empty values inherit the
    /// source manifest so existing album files keep their current behavior.
    /// </summary>
    public string ContentKindOverride { get; set; } = "";

    /// <summary>
    /// Immutable source building identity captured during package
    /// reconciliation. Keeping it on the album page makes grouping independent
    /// of the asynchronously hydrated runtime sheet cache.
    /// </summary>
    public string SourceBuildingIdSnapshot { get; set; } = "";

    public string SourceBuildingNameSnapshot { get; set; } = "";

    /// <summary>
    /// The drawing kind the source package declared, captured on the page.
    ///
    /// 🔴 THE BUILDING IDENTITY GOT THIS TREATMENT AND THE KIND DID NOT, and
    /// the gap is what a user reported as «2 өөр эх үүсвэртэй нэг барилга»
    /// refusing to order correctly. One building's sheets arrive from two
    /// products; only one of those packages is on any given machine. The kind
    /// was read from the package entry, so on the device that did not hold that
    /// package it resolved to EMPTY - which ranks unclassified and sends the
    /// page to the end of its building, splitting the building in two.
    ///
    /// It looks correct on the machine that owns every source, which is exactly
    /// why it survived: «анх удаа тохируулахад зөв байрандаа ордог».
    ///
    /// Read only when the package is absent - a present package is still the
    /// authority, so a re-export that changes a sheet's kind is honoured.
    /// </summary>
    public string SourceContentKindSnapshot { get; set; } = "";

    /// <summary>The package's album group for the sheet (<c>SheetPackageEntry.Category</c>), kept for the same reason.</summary>
    public string SourceCategorySnapshot { get; set; } = "";

    /// <summary>
    /// Non-destructive crop applied while the source PDF is composed. This is
    /// intended for legacy PDFs that already contain another project's frame
    /// or title block; the original PDF remains untouched and vector content
    /// stays vector.
    /// </summary>
    public SourcePageCropDefinition? SourceCrop { get; set; }

    /// <summary>
    /// Optional Studio-owned facade narrative. Null inherits the source
    /// sheet's description; an explicit value remains project-local.
    /// </summary>
    public string? ElevationDescriptionOverride { get; set; }

    /// <summary>Per-page title-block people selected from the project team.</summary>
    public List<AlbumPageRoleAssignment> RoleAssignments { get; set; } = [];
}

public sealed class SourcePageCropDefinition
{
    public bool Enabled { get; set; }

    public double LeftMm { get; set; }

    public double TopMm { get; set; }

    public double RightMm { get; set; }

    public double BottomMm { get; set; }

    /// <summary>
    /// Placement adjustments applied after the non-destructive crop.
    /// Missing values in older project files retain the identity transform.
    /// </summary>
    public double OffsetXmm { get; set; }

    public double OffsetYmm { get; set; }

    public double ScalePercent { get; set; } = 100;

    public double RotationDegrees { get; set; }

    /// <summary>
    /// Whiteout regions stored in original-page normalized coordinates.
    /// They remove legacy borders, title blocks, notes, or other unwanted
    /// regions without modifying or rasterizing the source PDF.
    /// </summary>
    public List<SourcePageMaskDefinition> Masks { get; set; } = [];

    public SourcePageCropDefinition DeepClone() => new()
    {
        Enabled = Enabled,
        LeftMm = LeftMm,
        TopMm = TopMm,
        RightMm = RightMm,
        BottomMm = BottomMm,
        OffsetXmm = OffsetXmm,
        OffsetYmm = OffsetYmm,
        ScalePercent = ScalePercent,
        RotationDegrees = RotationDegrees,
        Masks = (Masks ?? [])
            .Where(mask => mask is not null)
            .Select(mask => mask.DeepClone())
            .ToList(),
    };
}

public enum SourcePageMaskShape
{
    Rectangle,
    Polygon,
}

public sealed class SourcePagePointDefinition
{
    public double X { get; set; }

    public double Y { get; set; }
}

public sealed class SourcePageMaskDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public SourcePageMaskShape Shape { get; set; }

    public List<SourcePagePointDefinition> Points { get; set; } = [];

    public SourcePageMaskDefinition DeepClone() => new()
    {
        Id = Id,
        Shape = Shape,
        Points = (Points ?? [])
            .Where(point => point is not null)
            .Select(point => new SourcePagePointDefinition
            {
                X = point.X,
                Y = point.Y,
            })
            .ToList(),
    };
}

public static class AlbumPageSourceMetadata
{
    /// <summary>
    /// The kind of drawing on this page: what a person chose, else what the
    /// package declared, else what the package declared LAST TIME IT WAS HERE.
    ///
    /// 🔴 THE THIRD FALLBACK IS NOT COSMETIC. A page whose source package is
    /// not on this machine - because the sheet belongs to another member of the
    /// project - has no entry to read, and without the snapshot its kind
    /// resolves to empty. Empty ranks unclassified, which sorts the page to the
    /// end of its building and splits a building whose sheets came from two
    /// products across two machines.
    /// </summary>
    public static string ResolveContentKind(
        AlbumPageDefinition page,
        ErkS.Platform.Contracts.SheetPackageEntry entry)
    {
        if (!string.IsNullOrWhiteSpace(page.ContentKindOverride))
            return page.ContentKindOverride.Trim();

        string declared = entry.ContentKind?.Trim() ?? "";
        return declared.Length > 0
            ? declared
            : page.SourceContentKindSnapshot?.Trim() ?? "";
    }
}

public static class DrawingScaleText
{
    public static string Resolve(
        AlbumPageDefinition page,
        ErkS.Platform.Contracts.SheetPackageEntry? entry) =>
        Normalize(page.ScaleTextOverride is null
            ? entry?.ScaleText
            : page.ScaleTextOverride);

    public static string Normalize(string? value)
    {
        string trimmed = (value ?? "").Trim();
        // Only a numeric scale loses its spaces («1 : 100» → «1:100»). A
        // worded one keeps them, single-spaced (PFR, 2026-10-21: «Заасны
        // дагуу» printed as «Заасныдагуу»).
        if (!trimmed.All(character => char.IsDigit(character) || char.IsWhiteSpace(character) || character is ':' or '/' or '.'))
            return string.Join(' ', trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        string text = string.Concat(trimmed.Where(character => !char.IsWhiteSpace(character)));
        if (text.Length == 0)
            return "";

        if (text.All(char.IsDigit))
            return $"1:{text}";

        if (text.Length > 2 &&
            (text.StartsWith("1:", StringComparison.Ordinal) ||
             text.StartsWith("1/", StringComparison.Ordinal)) &&
            text[2..].All(char.IsDigit))
        {
            return $"1:{text[2..]}";
        }

        return text;
    }
}

public enum PagePlacementMode
{
    FitDrawingArea,
    FullPage,
    FillCrop,
    PreserveDrawingSpace,
    PreservePhysicalSize,
}
