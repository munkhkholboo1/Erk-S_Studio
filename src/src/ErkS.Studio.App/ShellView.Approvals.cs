using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ErkS.Platform.Core;

namespace ErkS.Studio;

internal sealed partial class ShellView
{
    private readonly StackPanel approvedByRowsPanel = new();
    private readonly StackPanel endorsedByRowsPanel = new();
    private readonly List<ApprovalEditorRow> approvedByEditorRows = [];
    private readonly List<ApprovalEditorRow> endorsedByEditorRows = [];
    private readonly StackPanel concurredByRowsPanel = new();
    private readonly List<ApprovalEditorRow> concurredByEditorRows = [];
    private readonly StackPanel reviewedByRowsPanel = new();
    private readonly List<ApprovalEditorRow> reviewedByEditorRows = [];
    private readonly StackPanel sectionConsentRowsPanel = new();
    private readonly List<ApprovalEditorRow> sectionConsentEditorRows = [];
    private readonly Button addSectionConsentButton = StudioWidgets.CreateActionButton(
        StudioIcons.Add,
        "Бүлгийн инженер нэмэх",
        "Ажлын зургийн ЗӨВШӨӨРӨЛЦСӨН хүснэгтэд мөр нэмэх");
    private readonly Button addApprovedByButton = StudioWidgets.CreateActionButton(
        StudioIcons.Add,
        "Батлах албан тушаалтан нэмэх",
        "БАТЛАВ хэсэгт мөр нэмэх");
    private readonly Button addEndorsedByButton = StudioWidgets.CreateActionButton(
        StudioIcons.Add,
        "Зөвшөөрөлцөх албан тушаалтан нэмэх",
        "ЗӨВШӨӨРӨЛЦСӨН хэсэгт мөр нэмэх");
    private readonly Button addConcurredByButton = StudioWidgets.CreateActionButton(
        StudioIcons.Add,
        "Зөвшилцөх байгууллага нэмэх",
        "ЗӨВШИЛЦСӨН хэсэгт мөр нэмэх");
    private readonly Button addReviewedByButton = StudioWidgets.CreateActionButton(
        StudioIcons.Add,
        "Хянах албан тушаалтан нэмэх",
        "ХЯНАСАН хэсэгт мөр нэмэх (хамгийн ихдээ хоёр)");
    /// <summary>
    /// 🔴 THE LAST LINK OF №25. The directory is filled, the address
    /// resolves to a district, and until this button existed nothing called
    /// OfficialsProposal at all - a rule written, tested and never wired, which
    /// is its own defect: it looks finished from every side except the one the
    /// owner uses.
    /// </summary>
    private readonly Button suggestFromAddressButton = StudioWidgets.CreateButton(
        "Хаягаар санал болгох");
    private bool approvalEditorInitialized;

    private UIElement BuildConceptApprovalEditor()
    {
        if (!approvalEditorInitialized)
        {
            addApprovedByButton.Click += (_, _) => AddApprovalRow(ApprovalRosterKind.ApprovedBy);
            addEndorsedByButton.Click += (_, _) => AddApprovalRow(ApprovalRosterKind.EndorsedBy);
            addConcurredByButton.Click += (_, _) => AddApprovalRow(ApprovalRosterKind.ConcurredBy);
            addReviewedByButton.Click += (_, _) => AddApprovalRow(ApprovalRosterKind.ReviewedBy);
            addSectionConsentButton.Click += (_, _) => AddApprovalRow(ApprovalRosterKind.SectionConsent);
            suggestFromAddressButton.Click += (_, _) => SuggestApprovalsFromAddress();
            approvalEditorInitialized = true;
        }

        var root = new StackPanel();
        root.Children.Add(StudioWidgets.CreateHint(
            "Энэ жагсаалт нүүр хуудасны бичиглэлд хэрэглэгдэнэ. Cloud ERA төслийн багийн эрх, гишүүнчлэлээс тусдаа мэдээлэл."));

        root.Children.Add(StudioWidgets.CreateSectionHeader("БАТЛАВ"));
        root.Children.Add(StudioWidgets.CreateHint(
            "Ерөнхий архитекторуудыг нүүр хуудсанд гарах дарааллаар оруулна. Нэгээс гурав хүртэл мөртэй байж болно."));
        root.Children.Add(BuildApprovalColumnHeader(ApprovalRosterKind.ApprovedBy));
        root.Children.Add(approvedByRowsPanel);
        addApprovedByButton.HorizontalAlignment = HorizontalAlignment.Left;
        root.Children.Add(addApprovedByButton);

        root.Children.Add(StudioWidgets.CreateSectionHeader("ЗӨВШӨӨРӨЛЦСӨН"));
        root.Children.Add(StudioWidgets.CreateHint(
            "Загвар зургийг зөвшөөрөлцөх байгууллага, албан тушаалтанг нүүр хуудсанд гарах дарааллаар оруулна. Хоёроос зургаа хүртэл мөртэй байна."));
        root.Children.Add(StudioWidgets.CreateHint(
            "Нүүр талын ХЯНАВ хэсэгт орох албан тушаалтнуудыг энэ жагсаалтаас сонгоно. Бүх зөвшөөрөлцсөн тал автоматаар орохгүй."));
        root.Children.Add(BuildApprovalColumnHeader(ApprovalRosterKind.EndorsedBy));
        root.Children.Add(endorsedByRowsPanel);
        addEndorsedByButton.HorizontalAlignment = HorizontalAlignment.Left;
        root.Children.Add(addEndorsedByButton);

        root.Children.Add(StudioWidgets.CreateSectionHeader("ЗӨВШИЛЦСӨН"));
        root.Children.Add(StudioWidgets.CreateHint(
            "ЗӨВШИЛЦСӨН нь ЗАГВАР ЗУРГИЙН шатны жагсаалт: онцгой байдал, эрүүл мэндийн " +
            "байгууллагууд загвар зургийг зөвшилцдөг. Эдгээр мөр 2026 оны загвар зургийн " +
            "нүүр хуудасны зүүн дээд хүснэгтэд хэвлэгдэнэ."));
        root.Children.Add(BuildApprovalColumnHeader(ApprovalRosterKind.ConcurredBy));
        root.Children.Add(concurredByRowsPanel);
        addConcurredByButton.HorizontalAlignment = HorizontalAlignment.Left;
        root.Children.Add(addConcurredByButton);

        root.Children.Add(StudioWidgets.CreateSectionHeader("ХЯНАСАН"));
        root.Children.Add(StudioWidgets.CreateHint(
            "ХЯНАСАН нь загвар зургийн нүүр хуудасны баруун дээд хүснэгт: хот " +
            "байгуулалтын газрын албан тушаалтнууд. Зурагт ХОЁР мөртэй тул " +
            "хоёроос олон мөр нэмэгдэхгүй. Бөглөөгүй мөр ч хэвлэгдэнэ — " +
            "цаасан маягт гарын үсэг зурах мөр шаарддаг."));
        root.Children.Add(BuildApprovalColumnHeader(ApprovalRosterKind.ReviewedBy));
        root.Children.Add(reviewedByRowsPanel);
        addReviewedByButton.HorizontalAlignment = HorizontalAlignment.Left;
        root.Children.Add(addReviewedByButton);

        root.Children.Add(StudioWidgets.CreateSectionHeader("АЖЛЫН ЗУРГИЙН ЗӨВШӨӨРӨЛЦСӨН"));
        root.Children.Add(StudioWidgets.CreateHint(
            "Ажлын зургийн хуудас бүрийн булангийн хүснэгтийн дээрх хүснэгт: тухайн " +
            "хуудсыг зөвшилцсөн бүлгийн инженерүүд (ББ, ХАС, ЦБУ, ХТ, ХД, ДГ …). " +
            "Загвар зургийн ЗӨВШИЛЦСӨН-өөс тусдаа. Revit хүснэгтийн хүрээг нөөцөлсөн " +
            "хуудсанд л хэвлэгдэнэ; хүрээнд багтаагүй хүнийг альбум үүсгэхэд мэдэгдэнэ."));
        root.Children.Add(BuildApprovalColumnHeader(ApprovalRosterKind.SectionConsent));
        root.Children.Add(sectionConsentRowsPanel);
        addSectionConsentButton.HorizontalAlignment = HorizontalAlignment.Left;
        root.Children.Add(addSectionConsentButton);

        suggestFromAddressButton.HorizontalAlignment = HorizontalAlignment.Left;
        suggestFromAddressButton.Margin = new Thickness(0, 12, 0, 0);
        root.Children.Add(suggestFromAddressButton);
        root.Children.Add(StudioWidgets.CreateHint(
            "Төслийн хаягийн сум, дүүргийн албан тушаалтнуудыг " +
            "ЖАГСААЛТАД САНАЛ БОЛГОНО. Нэмэгдсэн мөрийг засаж, хасаж болно; " +
            "Хадгалах хүртэл төсөлд орохгүй."));

        if (state.HasOpenProject)
            BindConceptApprovalEditor();
        return root;
    }


    /// <summary>
    /// Offers the officials the project's address knows about.
    ///
    /// 🔴 A PROPOSAL, NOT A WRITE - the owner settled this asking for the
    /// feature: «Онцгой байдлын ерөнхий газар болон эрүүл мэндийн яаманд
    /// хандахаар бол СОНГОДОГ байна». So the rows land in the DRAFT the person
    /// is already editing - visible, editable, removable, and saved only when they
    /// save. Nothing is overwritten and nothing reaches the project on its own.
    /// </summary>
    private void SuggestApprovalsFromAddress()
    {
        if (!state.HasOpenProject)
            return;

        string unitCode = OfficialsLookupKey.For(
            state.Project.Foundation.InitiationBasis.SiteLocation);
        if (unitCode.Length == 0)
        {
            // The address cannot answer. Said plainly rather than reported as
            // «nobody found», which would send somebody to the directory to look
            // for a row that was never going to be consulted.
            SetStatus(
                "Төслийн хаягт сум, дүүрэг сонгогдоогүй байна — " +
                "албан тушаалтан хайхад тэр түвшин хэрэгтэй.");
            return;
        }

        StudioOfficialsDirectory directory = StudioOfficialsDirectory.Live;
        directory.Load();

        List<ProjectApprovalEntry> concurred = ReadApprovalEntries(concurredByEditorRows);
        List<ProjectApprovalEntry> reviewed = ReadApprovalEntries(reviewedByEditorRows);

        IReadOnlyList<OfficialsProposalOutcome> outcomes = OfficialsProposalPlan.For(
            OfficialsProposal.For(directory.Officials(unitCode), concurred, reviewed),
            concurred,
            reviewed);

        // 🔴 THREE WAYS FOR NOTHING TO HAPPEN, AND THEY ARE FIXED IN THREE
        // DIFFERENT PLACES. Two of them are the person's to correct - the address,
        // or the directory - and the third is a real answer about this district.
        // Merged into one sentence, none of them tells anybody what to do next.
        if (directory.UnavailableReasonMn.Length > 0)
        {
            SetStatus(
                directory.UnavailableReasonMn +
                " Компани хуудсан дээрх «Албан тушаалтны лавлах»-аас бөглөнө.");
            return;
        }

        List<ProjectApprovalEntry> addedConcurred = [];
        List<ProjectApprovalEntry> addedReviewed = [];
        foreach (OfficialsProposalOutcome outcome in outcomes)
        {
            if (!outcome.WasAdded)
                continue;

            if (outcome.Block == OfficialsBlock.ReviewedBy)
                addedReviewed.Add(outcome.Entry.ToApprovalEntry());
            else
                addedConcurred.Add(outcome.Entry.ToApprovalEntry());
        }

        // 🔴 EMPTY PLACES ARE FILLED; WHAT SOMEBODY TYPED IS NEVER TOUCHED.
        // The automatic sits under the manual choice, so a written row cannot be
        // overwritten by a suggestion - and a blank row is a PLACE, which is why
        // pressing this after adding two blank rows fills them instead of
        // producing four.
        ReplaceApprovalRows(
            ApprovalRosterKind.ConcurredBy,
            OfficialsRosterFill.Apply(concurred, addedConcurred));
        ReplaceApprovalRows(
            ApprovalRosterKind.ReviewedBy,
            OfficialsRosterFill.Apply(reviewed, addedReviewed));
        RefreshConceptApprovalEditorUi();

        // A directory that lost rows on the way in is a third thing again: the
        // answer may be right and incomplete, and only its own sentence says so.
        string loss = directory.LossMn.Length > 0 ? " " + directory.LossMn : "";
        SetStatus(OfficialsProposalPlan.DescribeMn(outcomes) + loss);
    }

    private static Grid BuildApprovalColumnHeader(ApprovalRosterKind kind)
    {
        Grid grid = CreateApprovalGrid();
        grid.Margin = new Thickness(0, 4, 0, 4);
        AddHeader("№", 0, TextAlignment.Center);
        bool sectionConsent = kind == ApprovalRosterKind.SectionConsent;
        AddHeader(sectionConsent ? "Бүлгийн марк" : "Байгууллага", 1);
        AddHeader(sectionConsent ? "" : "Албан тушаал", 2);
        AddHeader("Нэр", 3);
        // «ХЯНАСАН» and «ХЯНАВ» are NOT the same thing, and the concept cover
        // is where they part: ХЯНАСАН is its own table on that sheet, while
        // ХЯНАВ is a flag on a ЗӨВШӨӨРӨЛЦСӨН row of the elevation header.
        // ЗӨВШИЛЦСӨН carries neither - its rows go to a table of their own -
        // so the column is left unlabelled rather than borrowing a word that
        // means something else two sections away.
        AddHeader(
            kind switch
            {
                ApprovalRosterKind.ApprovedBy => "Нүүр тал",
                ApprovalRosterKind.EndorsedBy => "Нүүр талын ХЯНАВ",
                _ => "",
            },
            4,
            TextAlignment.Center);

        void AddHeader(string text, int column, TextAlignment alignment = TextAlignment.Left)
        {
            var label = new TextBlock
            {
                Text = text,
                Foreground = StudioTheme.MutedTextBrush,
                FontSize = StudioTheme.HintFontSize,
                TextAlignment = alignment,
                Margin = new Thickness(6, 0, 6, 0),
            };
            Grid.SetColumn(label, column);
            grid.Children.Add(label);
        }

        return grid;
    }

    private void BindConceptApprovalEditor()
    {
        if (!approvalEditorInitialized || !state.HasOpenProject)
            return;

        ConceptCoverApprovalSnapshot snapshot = ConceptCoverApprovalResolver.Resolve(
            state.Project.Foundation.ApprovalWorkflow,
            state.Project.Foundation.PlanningTask);
        ReplaceApprovalRows(ApprovalRosterKind.ApprovedBy, snapshot.ApprovedBy);
        ReplaceApprovalRows(ApprovalRosterKind.EndorsedBy, snapshot.EndorsedBy);
        ReplaceApprovalRows(
            ApprovalRosterKind.ConcurredBy,
            state.Project.Foundation.ApprovalWorkflow.ConceptDesign.ConcurredBy);
        ReplaceApprovalRows(
            ApprovalRosterKind.ReviewedBy,
            state.Project.Foundation.ApprovalWorkflow.ConceptDesign.ReviewedBy);
        // The editor's rows carry a mark in the organisation box and a name in
        // the name box; the position box is hidden for this roster.
        ReplaceApprovalRows(
            ApprovalRosterKind.SectionConsent,
            state.Project.Foundation.ApprovalWorkflow.WorkingDrawingSectionConsent
                .Select(entry => new ProjectApprovalEntry
                {
                    Id = entry.Id,
                    OrganizationName = entry.SectionMark,
                    PersonName = entry.PersonName,
                }));
        RefreshConceptApprovalEditorUi();
    }

    private IReadOnlyList<WorkingDrawingSectionConsentEntry> CaptureSectionConsentDraft() =>
        WorkingDrawingSectionConsentList.Clean(
            ReadApprovalEntries(sectionConsentEditorRows).Select(entry => new WorkingDrawingSectionConsentEntry
            {
                Id = entry.Id,
                SectionMark = entry.OrganizationName,
                PersonName = entry.PersonName,
            }));

    private void ApplySectionConsentDraft(IReadOnlyList<WorkingDrawingSectionConsentEntry> draft)
    {
        state.Project.Foundation.ApprovalWorkflow ??= new ProjectApprovalWorkflow();
        state.Project.Foundation.ApprovalWorkflow.WorkingDrawingSectionConsent = draft
            .Select(entry => entry.Clone())
            .ToList();
    }

    private ConceptDesignApprovalRoster CaptureConceptDesignApprovalDraft() => new()
    {
        IsConfigured = true,
        ApprovedBy = ReadApprovalEntries(approvedByEditorRows),
        EndorsedBy = ReadApprovalEntries(endorsedByEditorRows),
        ConcurredBy = ReadApprovalEntries(concurredByEditorRows),
        ReviewedBy = ReadApprovalEntries(reviewedByEditorRows),
    };

    private static bool ConceptApprovalDiffers(
        ProjectApprovalWorkflow workflow,
        ConceptDesignApprovalRoster draft)
    {
        ConceptDesignApprovalRoster current = workflow.ConceptDesign;
        return current.IsConfigured != draft.IsConfigured ||
            EntriesDiffer(current.ApprovedBy, draft.ApprovedBy) ||
            EntriesDiffer(current.EndorsedBy, draft.EndorsedBy) ||
            EntriesDiffer(current.ConcurredBy, draft.ConcurredBy) ||
            EntriesDiffer(current.ReviewedBy, draft.ReviewedBy);
    }

    private static bool EntriesDiffer(
        IReadOnlyList<ProjectApprovalEntry> current,
        IReadOnlyList<ProjectApprovalEntry> draft)
    {
        if (current.Count != draft.Count)
            return true;
        for (var index = 0; index < current.Count; index++)
        {
            if (!string.Equals(current[index].OrganizationName, draft[index].OrganizationName, StringComparison.Ordinal) ||
                !string.Equals(current[index].PositionTitle, draft[index].PositionTitle, StringComparison.Ordinal) ||
                !string.Equals(current[index].PersonName, draft[index].PersonName, StringComparison.Ordinal) ||
                current[index].IncludeInElevationHeader != draft[index].IncludeInElevationHeader)
            {
                return true;
            }
        }

        return false;
    }

    private void ApplyConceptApprovalDraft(ConceptDesignApprovalRoster draft)
    {
        state.Project.Foundation.ApprovalWorkflow ??= new ProjectApprovalWorkflow();
        state.Project.Foundation.ApprovalWorkflow.ConceptDesign = draft.Clone();
    }

    private void AddApprovalRow(ApprovalRosterKind kind)
    {
        List<ApprovalEditorRow> rows = RowsFor(kind);
        int maximum = MaximumFor(kind);
        List<ProjectApprovalEntry> entries = ReadApprovalEntries(rows);
        if (entries.Count >= maximum)
        {
            // A CEILING and a COMFORT LIMIT are different things. БАТЛАВ and
            // ЗӨВШӨӨРӨЛЦСӨН print into a fixed number of slots on the cover, so
            // a further row has nowhere to go and refusing is the truth.
            // ЗӨВШИЛЦСӨН divides a fixed height by however many rows there are,
            // so a seventh party is merely cramped - and a project that really
            // has seven would otherwise be unable to produce its cover at all,
            // with no way round it. Cramped is ugly; blocked is a dead end.
            if (RefusesBeyondMaximum(kind))
            {
                SetStatus($"{RosterLabel(kind)} хэсэг хамгийн ихдээ {maximum} мөртэй байна.");
                return;
            }

            SetStatus(
                $"{RosterLabel(kind)} хэсэгт {entries.Count + 1} мөр боллоо — " +
                $"нүүр хуудсанд {maximum}-аас олон мөр нягт харагдана.");
        }

        entries.Add(new ProjectApprovalEntry());
        ReplaceApprovalRows(kind, entries);
        RefreshConceptApprovalEditorUi();
        RowsFor(kind)[^1].OrganizationBox.Focus();
    }

    private void RemoveApprovalRow(ApprovalRosterKind kind, ApprovalEditorRow row)
    {
        List<ApprovalEditorRow> rows = RowsFor(kind);
        int minimum = MinimumFor(kind);
        int index = rows.IndexOf(row);
        if (index < 0)
            return;
        if (rows.Count <= minimum)
        {
            SetStatus($"{RosterLabel(kind)} хэсэг хамгийн багадаа {minimum} мөртэй байна.");
            return;
        }

        List<ProjectApprovalEntry> entries = ReadApprovalEntries(rows);
        entries.RemoveAt(index);
        ReplaceApprovalRows(kind, entries);
        RefreshConceptApprovalEditorUi();
    }

    private void MoveApprovalRow(ApprovalRosterKind kind, ApprovalEditorRow row, int direction)
    {
        List<ApprovalEditorRow> rows = RowsFor(kind);
        int index = rows.IndexOf(row);
        int target = index + direction;
        if (index < 0 || target < 0 || target >= rows.Count)
            return;

        List<ProjectApprovalEntry> entries = ReadApprovalEntries(rows);
        (entries[index], entries[target]) = (entries[target], entries[index]);
        ReplaceApprovalRows(kind, entries);
        RefreshConceptApprovalEditorUi();
        RowsFor(kind)[target].OrganizationBox.Focus();
    }

    private void ReplaceApprovalRows(
        ApprovalRosterKind kind,
        IEnumerable<ProjectApprovalEntry> source)
    {
        List<ApprovalEditorRow> rows = RowsFor(kind);
        StackPanel panel = PanelFor(kind);
        rows.Clear();
        panel.Children.Clear();

        // NOT truncated for a roster that only warns: cutting the list here
        // would delete a party the moment the project was opened, and the row
        // would be gone before anyone read the warning about it.
        IEnumerable<ProjectApprovalEntry> incoming = RefusesBeyondMaximum(kind)
            ? source.Take(MaximumFor(kind))
            : source;
        foreach (ProjectApprovalEntry sourceEntry in incoming)
        {
            ProjectApprovalEntry entry = sourceEntry.Clone();
            entry.Normalize();
            ApprovalEditorRow row = CreateApprovalEditorRow(kind, entry, rows.Count);
            rows.Add(row);
            panel.Children.Add(row.Root);
        }

        while (rows.Count < MinimumFor(kind))
        {
            var entry = new ProjectApprovalEntry
            {
                PositionTitle = kind == ApprovalRosterKind.ApprovedBy && rows.Count == 0
                    ? "Ерөнхий архитектор"
                    : "",
            };
            ApprovalEditorRow row = CreateApprovalEditorRow(kind, entry, rows.Count);
            rows.Add(row);
            panel.Children.Add(row.Root);
        }
    }

    private ApprovalEditorRow CreateApprovalEditorRow(
        ApprovalRosterKind kind,
        ProjectApprovalEntry entry,
        int index)
    {
        Grid root = CreateApprovalGrid();
        root.Margin = new Thickness(0, 0, 0, StudioTheme.SpaceXs);

        var number = new TextBlock
        {
            Text = (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
            Foreground = StudioTheme.MutedTextBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(number, 0);
        root.Children.Add(number);

        var organization = new TextBox { Text = entry.OrganizationName, Margin = new Thickness(3, 0, 3, 0) };
        var position = new TextBox
        {
            Text = entry.PositionTitle,
            Margin = new Thickness(3, 0, 3, 0),
            // A section engineer is a mark and a name; there is no position to type.
            Visibility = kind == ApprovalRosterKind.SectionConsent ? Visibility.Collapsed : Visibility.Visible,
        };
        var person = new TextBox { Text = entry.PersonName, Margin = new Thickness(3, 0, 3, 0) };
        Grid.SetColumn(organization, 1);
        Grid.SetColumn(position, 2);
        Grid.SetColumn(person, 3);
        root.Children.Add(organization);
        root.Children.Add(position);
        root.Children.Add(person);

        var elevationHeader = new CheckBox
        {
            Content = kind == ApprovalRosterKind.ApprovedBy ? "БАТЛАВ" : "ХЯНАВ",
            IsChecked = kind == ApprovalRosterKind.ApprovedBy || entry.IncludeInElevationHeader,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            // ЗӨВШИЛЦСӨН has no elevation-header flag: its rows print in their
            // own table on the concept cover, not as a marked subset of another
            // section. Showing the box would offer a choice with no effect.
            Visibility = kind == ApprovalRosterKind.ConcurredBy || kind == ApprovalRosterKind.SectionConsent
                ? Visibility.Collapsed
                : Visibility.Visible,
            ToolTip = kind == ApprovalRosterKind.ApprovedBy
                ? "Нүүр хуудсан дээрх БАТЛАВ албан тушаалтан нүүр талын хуудсанд мөн орно."
                : "Сонговол энэ албан тушаалтан нүүр талын ХЯНАВ хэсэгт орно.",
        };
        Grid.SetColumn(elevationHeader, 4);
        root.Children.Add(elevationHeader);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        var up = StudioWidgets.CreateActionIconButton(StudioIcons.MoveUp, "Дээш зөөх");
        var down = StudioWidgets.CreateActionIconButton(StudioIcons.MoveDown, "Доош зөөх");
        var remove = StudioWidgets.CreateActionIconButton(StudioIcons.Remove, "Мөр хасах");
        actions.Children.Add(up);
        actions.Children.Add(down);
        actions.Children.Add(remove);
        Grid.SetColumn(actions, 5);
        root.Children.Add(actions);

        var row = new ApprovalEditorRow(
            entry.Id,
            root,
            organization,
            position,
            person,
            elevationHeader,
            kind,
            up,
            down,
            remove);
        up.Click += (_, _) => MoveApprovalRow(kind, row, -1);
        down.Click += (_, _) => MoveApprovalRow(kind, row, 1);
        remove.Click += (_, _) => RemoveApprovalRow(kind, row);
        return row;
    }

    private void RefreshConceptApprovalEditorUi()
    {
        bool editable = state.HasOpenProject && foundationEditMode &&
            !foundationSaveInProgress && CanEditProjectInformation();
        RefreshRows(ApprovalRosterKind.ApprovedBy, editable);
        RefreshRows(ApprovalRosterKind.EndorsedBy, editable);
        RefreshRows(ApprovalRosterKind.SectionConsent, editable);
        addSectionConsentButton.IsEnabled = editable;
        addApprovedByButton.IsEnabled = editable &&
            approvedByEditorRows.Count < ProjectApprovalRosterLimits.MaxApprovedBy;
        addEndorsedByButton.IsEnabled = editable &&
            endorsedByEditorRows.Count < ProjectApprovalRosterLimits.MaxEndorsedBy;
    }

    private void RefreshRows(ApprovalRosterKind kind, bool editable)
    {
        List<ApprovalEditorRow> rows = RowsFor(kind);
        for (var index = 0; index < rows.Count; index++)
        {
            ApprovalEditorRow row = rows[index];
            row.OrganizationBox.IsReadOnly = !editable;
            row.PositionBox.IsReadOnly = !editable;
            row.PersonBox.IsReadOnly = !editable;
            row.ElevationHeaderCheck.IsEnabled = editable && kind == ApprovalRosterKind.EndorsedBy;
            row.UpButton.IsEnabled = editable && index > 0;
            row.DownButton.IsEnabled = editable && index < rows.Count - 1;
            row.RemoveButton.IsEnabled = editable && rows.Count > MinimumFor(kind);
        }
    }

    private static List<ProjectApprovalEntry> ReadApprovalEntries(IEnumerable<ApprovalEditorRow> rows) =>
        rows.Select(row => new ProjectApprovalEntry
        {
            Id = row.Id,
            OrganizationName = row.OrganizationBox.Text.Trim(),
            PositionTitle = row.PositionBox.Text.Trim(),
            PersonName = row.PersonBox.Text.Trim(),
            IncludeInElevationHeader = row.Kind == ApprovalRosterKind.EndorsedBy &&
                row.ElevationHeaderCheck.IsChecked == true,
        }).ToList();

    private static Grid CreateApprovalGrid()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star), MinWidth = 150 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star), MinWidth = 160 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star), MinWidth = 130 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
        return grid;
    }

    // SWITCHES, NOT TERNARIES. Every one of these read "ApprovedBy ? a : b",
    // so the moment a third roster existed it would have been silently treated
    // as ЗӨВШӨӨРӨЛЦСӨН - its rows written into another list, its limits taken
    // from another section, its label naming another block. A ternary answers
    // a two-valued question and keeps answering it after the question changes.
    private List<ApprovalEditorRow> RowsFor(ApprovalRosterKind kind) => kind switch
    {
        ApprovalRosterKind.ApprovedBy => approvedByEditorRows,
        ApprovalRosterKind.EndorsedBy => endorsedByEditorRows,
        ApprovalRosterKind.ConcurredBy => concurredByEditorRows,
        ApprovalRosterKind.ReviewedBy => reviewedByEditorRows,
        ApprovalRosterKind.SectionConsent => sectionConsentEditorRows,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private StackPanel PanelFor(ApprovalRosterKind kind) => kind switch
    {
        ApprovalRosterKind.ApprovedBy => approvedByRowsPanel,
        ApprovalRosterKind.EndorsedBy => endorsedByRowsPanel,
        ApprovalRosterKind.ConcurredBy => concurredByRowsPanel,
        ApprovalRosterKind.ReviewedBy => reviewedByRowsPanel,
        ApprovalRosterKind.SectionConsent => sectionConsentRowsPanel,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static int MinimumFor(ApprovalRosterKind kind) => kind switch
    {
        ApprovalRosterKind.ApprovedBy => ProjectApprovalRosterLimits.MinApprovedBy,
        ApprovalRosterKind.EndorsedBy => ProjectApprovalRosterLimits.MinEndorsedBy,
        ApprovalRosterKind.ConcurredBy => ProjectApprovalRosterLimits.MinConcurredBy,
        ApprovalRosterKind.ReviewedBy => ProjectApprovalRosterLimits.MinReviewedBy,
        ApprovalRosterKind.SectionConsent => ProjectApprovalRosterLimits.MinSectionConsent,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static int MaximumFor(ApprovalRosterKind kind) => kind switch
    {
        ApprovalRosterKind.ApprovedBy => ProjectApprovalRosterLimits.MaxApprovedBy,
        ApprovalRosterKind.EndorsedBy => ProjectApprovalRosterLimits.MaxEndorsedBy,
        ApprovalRosterKind.ConcurredBy => ProjectApprovalRosterLimits.MaxConcurredBy,
        ApprovalRosterKind.ReviewedBy => ProjectApprovalRosterLimits.MaxReviewedBy,
        ApprovalRosterKind.SectionConsent => ProjectApprovalRosterLimits.MaxSectionConsent,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>
    /// Whether passing the maximum is refused, or allowed with a visible
    /// warning. See <see cref="AddApprovalRow"/> for why the two rosters differ.
    /// </summary>
    private static bool RefusesBeyondMaximum(ApprovalRosterKind kind) => kind switch
    {
        ApprovalRosterKind.ApprovedBy => true,
        ApprovalRosterKind.EndorsedBy => true,
        ApprovalRosterKind.ConcurredBy => false,

        // 🔴 A REFUSAL, NOT A WARNING - unlike its neighbour. ХЯНАСАН prints at
        // the drawing's own two rows, so a third has nowhere to go; ЗӨВШИЛЦСӨН
        // divides its height by whatever it holds, so a seventh party is only
        // cramped. The cap lives HERE, in sight of the person typing, because
        // the store deliberately does not truncate: dropping a row at save time
        // would destroy their work with nothing on screen having said so.
        ApprovalRosterKind.ReviewedBy => true,

        // The frame Revit reserved decides how many print; the build names the
        // rest. Refusing here would leave no way to record the seventh engineer.
        ApprovalRosterKind.SectionConsent => false,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static string RosterLabel(ApprovalRosterKind kind) => kind switch
    {
        ApprovalRosterKind.ApprovedBy => "БАТЛАВ",
        ApprovalRosterKind.EndorsedBy => "ЗӨВШӨӨРӨЛЦСӨН",
        ApprovalRosterKind.ConcurredBy => "ЗӨВШИЛЦСӨН",
        ApprovalRosterKind.ReviewedBy => "ХЯНАСАН",
        ApprovalRosterKind.SectionConsent => "Ажлын зургийн ЗӨВШӨӨРӨЛЦСӨН",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private enum ApprovalRosterKind
    {
        ApprovedBy,
        EndorsedBy,
        ConcurredBy,
        ReviewedBy,
        SectionConsent,
    }

    private sealed record ApprovalEditorRow(
        string Id,
        Grid Root,
        TextBox OrganizationBox,
        TextBox PositionBox,
        TextBox PersonBox,
        CheckBox ElevationHeaderCheck,
        ApprovalRosterKind Kind,
        Button UpButton,
        Button DownButton,
        Button RemoveButton);
}
