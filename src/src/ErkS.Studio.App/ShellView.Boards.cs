using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using ErkS.Platform.Core;
using ErkS.Platform.Pdf;

namespace ErkS.Studio;

/// <summary>
/// Самбар: the project composed rather than listed. Many pieces of its own
/// material on one large sheet, where a grid puts them - which is what a
/// competition submission is, and what a page-per-item portfolio cannot say.
///
/// The portfolio remains the pool this draws from. An item there records what
/// arrived and keeps its link to the source that sent it; a card here decides
/// what appears where. That is why one render can be on three boards, and why
/// nothing about anyone's existing portfolio had to change.
/// </summary>
internal sealed partial class ShellView
{
    private readonly ListBox boardList = new() { MinWidth = 190, MaxHeight = 190 };
    private readonly BoardCanvasSurface boardCanvas = new() { MinHeight = 420 };
    private readonly TextBox boardWidthBox = new() { Width = 80 };
    private readonly TextBox boardHeightBox = new() { Width = 80 };
    private readonly TextBox boardColumnsBox = new() { Width = 56 };
    private readonly TextBox boardRowsBox = new() { Width = 56 };
    private readonly TextBox boardGutterBox = new() { Width = 56 };
    private readonly TextBox boardMarginBox = new() { Width = 56 };
    private readonly ComboBox boardCardKindBox = new() { MinWidth = 180 };
    private readonly ComboBox boardPlanCardBox = new() { MinWidth = 180 };
    private readonly Button boardPlanFileButton = StudioWidgets.CreateButton("Ерөнхий төлөвлөгөө сонгох");
    private readonly TextBlock boardPlanFileText = new()
    {
        Foreground = StudioTheme.MutedTextBrush,
        FontSize = StudioTheme.HintFontSize,
        TextWrapping = TextWrapping.Wrap,
    };
    private readonly CheckBox boardConfirmCheck = new()
    {
        Content = "Хойд зүгийг баталсан",
        Margin = new Thickness(0, 4, 0, 0),
    };
    private readonly ComboBox boardAssetBox = new() { MinWidth = 260 };
    private readonly ComboBox boardCardLayoutBox = new() { MinWidth = 180 };
    private readonly TextBox boardCardCaptionBox = new();
    private readonly ComboBox boardDpiBox = new() { Width = 90 };
    private readonly TextBlock boardCardSizeText = new()
    {
        Foreground = StudioTheme.TextBrush,
        FontSize = 15,
        TextWrapping = TextWrapping.Wrap,
    };
    private readonly TextBlock boardSummary = new()
    {
        Foreground = StudioTheme.MutedTextBrush,
        FontSize = StudioTheme.HintFontSize,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 8, 0, 0),
    };
    private readonly Button boardAddButton = StudioWidgets.CreateActionButton(
        StudioIcons.Add, "Самбар нэмэх", "Цувралд шинэ самбар нэмэх");
    private readonly Button boardRemoveButton = StudioWidgets.CreateActionButton(
        StudioIcons.Remove, "Самбар устгах", "Сонгосон самбарыг цувралаас хасах");
    private readonly Button boardAddCardButton = StudioWidgets.CreateActionButton(
        StudioIcons.AddToSheet, "Карт нэмэх", "Самбар дээр шинэ байрлуулагч карт нэмэх");
    private readonly Button boardRemoveCardButton = StudioWidgets.CreateActionButton(
        StudioIcons.RemoveFromSheet, "Карт устгах", "Сонгосон картыг самбараас хасах");
    private readonly Button boardCopySizeButton = StudioWidgets.CreateButton("Хэмжээг хуулах");
    private readonly TextBox boardCardWidthBox = new() { Width = 74 };
    private readonly TextBox boardCardHeightBox = new() { Width = 74 };
    private readonly Button boardCardFollowGridButton = StudioWidgets.CreateInlineButton("Тор дагах");
    private readonly Button boardZoomFitButton = StudioWidgets.CreateButton("Багтаах");
    private readonly Button boardZoomInButton = StudioWidgets.CreateButton("+");
    private readonly Button boardZoomOutButton = StudioWidgets.CreateButton("−");
    private readonly Button boardZoomActualButton = StudioWidgets.CreateButton("100%");
    private readonly TextBlock boardZoomText = new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(8, 0, 8, 0),
        Foreground = StudioTheme.MutedTextBrush,
        MinWidth = 52,
        TextAlignment = TextAlignment.Center,
    };
    private readonly Button boardBuildButton = StudioWidgets.CreatePrimaryButton("PDF үүсгэх");
    private readonly Button boardOpenButton = StudioWidgets.CreateButton("PDF нээх");
    private bool boardInspectorSuspended;

    private ProjectBoardSeries Boards => state.Project.Boards;

    private ProjectBoard? SelectedBoard => boardList.SelectedItem is BoardRow row
        ? Boards.Boards.FirstOrDefault(item => item.Id == row.Id)
        : null;

    private UIElement BuildBoardsPage()
    {
        boardCardLayoutBox.ItemsSource = new[]
        {
            new PortfolioLayoutChoice(ProjectPortfolioLayouts.FitPage, "Картад бүтнээр"),
            new PortfolioLayoutChoice(ProjectPortfolioLayouts.Contain, "Захтай, бүтнээр"),
            new PortfolioLayoutChoice(ProjectPortfolioLayouts.FullBleed, "Карт дүүрэн (тайрна)"),
        };
        boardCardLayoutBox.DisplayMemberPath = nameof(PortfolioLayoutChoice.Label);
        boardCardKindBox.ItemsSource = new[]
        {
            new PortfolioLayoutChoice(BoardElementKinds.Card, "Материалын карт"),
            new PortfolioLayoutChoice(BoardElementKinds.Legend, "Тэмдэглэгээ (легенд)"),
            new PortfolioLayoutChoice(BoardElementKinds.NorthArrow, "Хойд сум"),
            new PortfolioLayoutChoice(BoardElementKinds.ScaleBar, "Масштабын шугам"),
        };
        boardCardKindBox.DisplayMemberPath = nameof(PortfolioLayoutChoice.Label);
        boardPlanCardBox.DisplayMemberPath = nameof(BoardAssetChoice.Label);
        boardCardKindBox.SelectionChanged += (_, _) => ApplyBoardInspector();
        boardPlanCardBox.SelectionChanged += (_, _) => ApplyBoardInspector();
        boardConfirmCheck.Checked += (_, _) => ApplyBoardInspector();
        boardConfirmCheck.Unchecked += (_, _) => ApplyBoardInspector();
        boardPlanFileButton.Click += (_, _) => ChooseBoardPlanFile();
        boardDpiBox.ItemsSource = new[] { 150, 200, 300, 600 };
        boardDpiBox.SelectedItem = 300;
        boardDpiBox.SelectionChanged += (_, _) => RefreshBoardInspector();

        boardCanvas.DescribeCard = DescribeBoardCard;
        boardCanvas.SelectionChanged += (_, _) => RefreshBoardInspector();
        boardCanvas.CardChanged += (_, _) =>
        {
            RefreshBoardInspector();
            state.SaveProject();
        };

        boardList.SelectionChanged += (_, _) => ShowSelectedBoard();
        boardAddButton.Click += (_, _) => AddBoard();
        boardRemoveButton.Click += (_, _) => RemoveBoard();
        boardAddCardButton.Click += (_, _) => AddBoardCard();
        boardRemoveCardButton.Click += (_, _) => RemoveBoardCard();
        boardCopySizeButton.Click += (_, _) => CopyBoardCardSize();
        boardZoomFitButton.Click += (_, _) => boardCanvas.ZoomToFit();
        boardZoomInButton.Click += (_, _) => boardCanvas.ZoomBy(1.25);
        boardZoomOutButton.Click += (_, _) => boardCanvas.ZoomBy(1 / 1.25);
        boardZoomActualButton.Click += (_, _) => boardCanvas.ZoomToActualSize();
        boardCanvas.ZoomChanged += (_, _) => ShowBoardZoom();
        boardCardWidthBox.LostFocus += (_, _) => ApplyBoardCardSize();
        boardCardHeightBox.LostFocus += (_, _) => ApplyBoardCardSize();
        boardCardWidthBox.KeyDown += (_, e) => CommitBoardCardSizeOnEnter(e);
        boardCardHeightBox.KeyDown += (_, e) => CommitBoardCardSizeOnEnter(e);
        boardCardFollowGridButton.Click += (_, _) => ReturnBoardCardToGrid();
        boardBuildButton.Click += (_, _) => BuildBoardPdf();
        boardOpenButton.Click += (_, _) => OpenBoardPdf();
        boardAssetBox.SelectionChanged += (_, _) => ApplyBoardInspector();
        boardCardLayoutBox.SelectionChanged += (_, _) => ApplyBoardInspector();
        boardCardCaptionBox.LostFocus += (_, _) => ApplyBoardInspector();
        boardWidthBox.LostFocus += (_, _) => ApplyBoardSetup();
        boardHeightBox.LostFocus += (_, _) => ApplyBoardSetup();
        boardColumnsBox.LostFocus += (_, _) => ApplyBoardSetup();
        boardRowsBox.LostFocus += (_, _) => ApplyBoardSetup();
        boardGutterBox.LostFocus += (_, _) => ApplyBoardSetup();
        boardMarginBox.LostFocus += (_, _) => ApplyBoardSetup();

        var page = new Grid { Margin = new Thickness(18) };
        page.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        page.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new StackPanel();
        header.Children.Add(StudioWidgets.CreateTitle("Самбар"));
        header.Children.Add(StudioWidgets.CreateHint(
            "Уралдааны график самбар. Портфолиод ирсэн материалаас карт байрлуулж, " +
            "нэг том хуудсан дээр зохион байгуулна. Карт бүр торонд наалддаг — " +
            "самбарын цэвэрхэн байдал тэгшилгээнээс гардаг."));
        var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 8) };
        actions.Children.Add(boardAddButton);
        actions.Children.Add(boardRemoveButton);
        actions.Children.Add(boardAddCardButton);
        actions.Children.Add(boardRemoveCardButton);
        actions.Children.Add(boardZoomOutButton);
        actions.Children.Add(boardZoomText);
        actions.Children.Add(boardZoomInButton);
        actions.Children.Add(boardZoomFitButton);
        actions.Children.Add(boardZoomActualButton);
        actions.Children.Add(boardBuildButton);
        actions.Children.Add(boardOpenButton);
        header.Children.Add(actions);
        Grid.SetColumnSpan(header, 2);
        page.Children.Add(header);

        var canvasHost = new Grid { Margin = new Thickness(0, 8, 12, 0) };
        canvasHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        canvasHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var boardPicker = new StackPanel { Orientation = Orientation.Horizontal };
        boardPicker.Children.Add(new TextBlock
        {
            Text = "Самбар:",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 6),
            Foreground = StudioTheme.MutedTextBrush,
        });
        boardList.MaxHeight = 34;
        boardPicker.Children.Add(boardList);
        canvasHost.Children.Add(boardPicker);
        Grid.SetRow(boardCanvas, 1);
        canvasHost.Children.Add(boardCanvas);
        Grid.SetRow(canvasHost, 1);
        page.Children.Add(canvasHost);

        var inspector = new StackPanel { Width = 340 };
        inspector.Children.Add(StudioWidgets.CreateSectionHeader("Сонгосон карт"));
        inspector.Children.Add(boardCardSizeText);
        var cardSizeRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        cardSizeRow.Children.Add(boardCardWidthBox);
        cardSizeRow.Children.Add(new TextBlock
        {
            Text = " × ",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = StudioTheme.MutedTextBrush,
        });
        cardSizeRow.Children.Add(boardCardHeightBox);
        cardSizeRow.Children.Add(new TextBlock
        {
            Text = " мм ",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = StudioTheme.MutedTextBrush,
        });
        cardSizeRow.Children.Add(boardCardFollowGridButton);
        inspector.Children.Add(StudioWidgets.CreateFormRow("Хэмжээ", cardSizeRow, 90));
        inspector.Children.Add(StudioWidgets.CreateHint(
            "Хэмжээг бичихэд карт яг тэр хэмжээтэй болно. Тор нь картын зүүн " +
            "дээд булангийн байрлалыг хэвээр барина — тэгшилгээ алдагдахгүй, " +
            "хэмжээ нь яг таарна. Булангаас нь татвал тор руугаа буцна."));
        inspector.Children.Add(boardCopySizeButton);
        inspector.Children.Add(StudioWidgets.CreateHint(
            "Энэ хэмжээг PFA эсвэл PFR дээрээ тохируулж эх бэлдээрэй — " +
            "картын харьцаанд тохирсон эх хамгийн цэвэр гарна."));
        inspector.Children.Add(StudioWidgets.CreateFormRow("Нягтрал", boardDpiBox, 90));
        inspector.Children.Add(StudioWidgets.CreateFormRow("Төрөл", boardCardKindBox, 90));
        inspector.Children.Add(StudioWidgets.CreateFormRow("Агуулга", boardAssetBox, 90));
        inspector.Children.Add(StudioWidgets.CreateFormRow("Байрлал", boardCardLayoutBox, 90));
        inspector.Children.Add(StudioWidgets.CreateFormRow("Тайлбар", boardCardCaptionBox, 90));
        inspector.Children.Add(boardPlanFileButton);
        inspector.Children.Add(boardPlanFileText);
        inspector.Children.Add(StudioWidgets.CreateFormRow("Тайлбарлах", boardPlanCardBox, 90));
        inspector.Children.Add(boardConfirmCheck);
        inspector.Children.Add(StudioWidgets.CreateHint(
            "Хойд зүг нь зурган дээр зарлагдаагүй бол сум автоматаар зурагдахгүй. " +
            "Дутуу сум ил харагдаж засагдана; буруу заасан сум үл үзэгдэх бөгөөд " +
            "шүүгчийн ширээн дээр илэрнэ."));

        inspector.Children.Add(StudioWidgets.CreateSectionHeader("Цуврал"));
        var sizeRow = new WrapPanel();
        sizeRow.Children.Add(boardWidthBox);
        sizeRow.Children.Add(new TextBlock
        {
            Text = " × ",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = StudioTheme.MutedTextBrush,
        });
        sizeRow.Children.Add(boardHeightBox);
        sizeRow.Children.Add(new TextBlock
        {
            Text = " мм",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = StudioTheme.MutedTextBrush,
        });
        inspector.Children.Add(StudioWidgets.CreateFormRow("Хэмжээ", sizeRow, 90));
        var gridRow = new WrapPanel();
        gridRow.Children.Add(boardColumnsBox);
        gridRow.Children.Add(new TextBlock
        {
            Text = " × ",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = StudioTheme.MutedTextBrush,
        });
        gridRow.Children.Add(boardRowsBox);
        inspector.Children.Add(StudioWidgets.CreateFormRow("Тор", gridRow, 90));
        inspector.Children.Add(StudioWidgets.CreateFormRow("Зай", boardGutterBox, 90));
        inspector.Children.Add(StudioWidgets.CreateFormRow("Зах", boardMarginBox, 90));
        inspector.Children.Add(StudioWidgets.CreateHint(
            "Тор, хэмжээ, зах нь цувралын шинж — бүх самбарт нэгэн адил үйлчилнэ. " +
            "Уралдааны самбарууд ижил харагдах ёстой."));
        inspector.Children.Add(boardSummary);
        Grid.SetRow(inspector, 1);
        Grid.SetColumn(inspector, 1);
        page.Children.Add(StudioWidgets.CreateScrollHost(inspector));
        UIElement inspectorHost = page.Children[^1];
        Grid.SetRow(inspectorHost, 1);
        Grid.SetColumn(inspectorHost, 1);

        return page;
    }

    private void RefreshBoards()
    {
        Boards.Normalize();
        if (Boards.Boards.Count == 0)
            Boards.Boards.Add(NewBoard());

        string? selectedId = (boardList.SelectedItem as BoardRow)?.Id;
        boardList.ItemsSource = Boards.OrderedBoards()
            .Select(item => new BoardRow(item.Id, DescribeBoard(item)))
            .ToList();
        boardList.DisplayMemberPath = nameof(BoardRow.Label);
        boardList.SelectedItem = (boardList.ItemsSource as IEnumerable<BoardRow>)?
            .FirstOrDefault(row => row.Id == selectedId)
            ?? (boardList.ItemsSource as IEnumerable<BoardRow>)?.FirstOrDefault();

        boardInspectorSuspended = true;
        boardWidthBox.Text = Boards.BoardWidthMm.ToString("0.#");
        boardHeightBox.Text = Boards.BoardHeightMm.ToString("0.#");
        boardColumnsBox.Text = Boards.Grid.Columns.ToString();
        boardRowsBox.Text = Boards.Grid.Rows.ToString();
        boardGutterBox.Text = Boards.Grid.ColumnGutterMm.ToString("0.#");
        boardMarginBox.Text = Boards.Grid.MarginLeftMm.ToString("0.#");
        boardInspectorSuspended = false;

        ShowSelectedBoard();
    }

    private void ShowSelectedBoard()
    {
        boardCanvas.Show(Boards, SelectedBoard);
        RefreshBoardInspector();
        ShowBoardZoom();
    }

    private void ShowBoardZoom() =>
        boardZoomText.Text = (boardCanvas.Zoom * 100).ToString("0") + "%";

    /// <summary>
    /// The size the user typed. It becomes the card's own, and the grid keeps
    /// only the corner it starts from.
    ///
    /// Snapping the typed figure to the nearest cell was the alternative and
    /// would have been useless: this number is what they take to AutoCAD or
    /// Revit to prepare artwork by hand, and a card that answered 372.4 when
    /// they asked for 380 would break that arrangement rather than serve it.
    /// Alignment - what a grid is actually for - survives on the corner.
    /// </summary>
    private void ApplyBoardCardSize()
    {
        if (boardInspectorSuspended || boardCanvas.Selected is not { } card)
            return;

        bool hasWidth = double.TryParse(boardCardWidthBox.Text, out double width) && width > 0;
        bool hasHeight = double.TryParse(boardCardHeightBox.Text, out double height) && height > 0;
        if (!hasWidth || !hasHeight)
        {
            // Half an answer is not one. The card keeps what it had and the
            // boxes are put back to it, so nothing changes behind their back.
            RefreshBoardInspector();
            return;
        }

        card.WidthMm = width;
        card.HeightMm = height;
        card.Normalize();
        state.SaveProject();
        boardCanvas.Redraw();
        RefreshBoardInspector();
    }

    private void CommitBoardCardSizeOnEnter(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter)
            return;
        ApplyBoardCardSize();
        e.Handled = true;
    }

    private void ReturnBoardCardToGrid()
    {
        if (boardCanvas.Selected is not { } card)
            return;
        card.WidthMm = 0;
        card.HeightMm = 0;
        card.Normalize();
        state.SaveProject();
        boardCanvas.Redraw();
        RefreshBoardInspector();
    }

    private void RefreshBoardInspector()
    {
        boardInspectorSuspended = true;
        BoardElement? card = boardCanvas.Selected;
        bool hasCard = card is not null;
        boardRemoveCardButton.IsEnabled = hasCard;
        boardCopySizeButton.IsEnabled = hasCard;
        boardAssetBox.IsEnabled = hasCard;
        boardCardWidthBox.IsEnabled = hasCard;
        boardCardHeightBox.IsEnabled = hasCard;
        boardCardLayoutBox.IsEnabled = hasCard;
        boardCardCaptionBox.IsEnabled = hasCard;

        boardAssetBox.ItemsSource = BoardAssetChoices();
        boardAssetBox.DisplayMemberPath = nameof(BoardAssetChoice.Label);

        boardPlanCardBox.ItemsSource = PlanCardChoices();
        if (card is null)
        {
            boardCardSizeText.Text = "Карт сонгоогүй байна.";
            boardCardWidthBox.Text = "";
            boardCardHeightBox.Text = "";
            boardCardFollowGridButton.Visibility = Visibility.Collapsed;
            boardCardCaptionBox.Text = "";
            boardAssetBox.SelectedItem = null;
            boardCardKindBox.SelectedItem = null;
            boardPlanFileText.Text = "";
            ShowCardControlsFor(null);
            boardInspectorSuspended = false;
            RefreshBoardSummary();
            return;
        }

        boardCardSizeText.Text = DescribeCardSize(card);
        // Always the size the card actually came out at, so a figure the board
        // had to limit is visible rather than left as the one that was typed.
        BoardRectMm? resolved = Boards.Resolve(card);
        boardCardWidthBox.Text = resolved is { } rect ? rect.WidthMm.ToString("0.#") : "";
        boardCardHeightBox.Text = resolved is { } size ? size.HeightMm.ToString("0.#") : "";
        boardCardFollowGridButton.Visibility =
            card.HasSizeOverride ? Visibility.Visible : Visibility.Collapsed;
        boardCardCaptionBox.Text = card.Caption;
        boardAssetBox.SelectedItem = (boardAssetBox.ItemsSource as IEnumerable<BoardAssetChoice>)?
            .FirstOrDefault(choice => choice.ItemId == card.AssetItemId);
        boardCardLayoutBox.SelectedItem = (boardCardLayoutBox.ItemsSource as IEnumerable<PortfolioLayoutChoice>)?
            .FirstOrDefault(choice => choice.Value == card.Layout);
        boardCardKindBox.SelectedItem = (boardCardKindBox.ItemsSource as IEnumerable<PortfolioLayoutChoice>)?
            .FirstOrDefault(choice => choice.Value == card.Kind);
        boardPlanCardBox.SelectedItem = (boardPlanCardBox.ItemsSource as IEnumerable<BoardAssetChoice>)?
            .FirstOrDefault(choice => choice.ItemId == card.PlanCardElementId);
        boardConfirmCheck.IsChecked = card.IsConfirmed;
        boardPlanFileText.Text = DescribeBoardPlanLink(card);
        ShowCardControlsFor(card);
        boardInspectorSuspended = false;
        RefreshBoardSummary();
    }

    /// <summary>
    /// Only what this kind of card can answer for. A legend has no layout and
    /// an image has nothing to confirm, and offering either would invite the
    /// user to set something that does nothing.
    /// </summary>
    private void ShowCardControlsFor(BoardElement? card)
    {
        bool isCard = card is not null && !card.IsAnnotation;
        bool isAnnotation = card is not null && card.IsAnnotation;
        boardAssetBox.IsEnabled = isCard;
        boardCardLayoutBox.IsEnabled = isCard;
        boardPlanFileButton.Visibility = isCard ? Visibility.Visible : Visibility.Collapsed;
        boardPlanFileText.Visibility = isCard ? Visibility.Visible : Visibility.Collapsed;
        boardPlanCardBox.IsEnabled = isAnnotation;
        boardConfirmCheck.Visibility =
            card?.Kind == BoardElementKinds.NorthArrow ? Visibility.Visible : Visibility.Collapsed;
        boardCardKindBox.IsEnabled = card is not null;
    }

    private string DescribeBoardPlanLink(BoardElement card)
    {
        if (Boards.FindPlan(card) is { } plan)
        {
            string path = string.IsNullOrWhiteSpace(state.ProjectPath)
                ? ""
                : ProjectWorkspacePaths.ResolveInsideProject(state.ProjectPath, plan.RelativePath);
            return $"{plan.Title} — {plan.ObjectCount} объект" +
                (path.Length > 0 && File.Exists(path) ? "" : "  — төслийн хуулбар олдсонгүй");
        }
        if (!string.IsNullOrWhiteSpace(card.PlanPath))
        {
            // Made before plans were brought into the project. It still draws,
            // but it depends on a file the project does not own.
            return Path.GetFileName(card.PlanPath) +
                (File.Exists(card.PlanPath) ? "  — төслөөс гадуур" : "  — файл олдсонгүй");
        }
        return "Ерөнхий төлөвлөгөө холбоогүй.";
    }

    /// <summary>The cards on this board that hold a plan an annotation could describe.</summary>
    private List<BoardAssetChoice> PlanCardChoices()
    {
        var choices = new List<BoardAssetChoice> { new("", "— заагаагүй —") };
        if (SelectedBoard is { } board)
        {
            choices.AddRange(board.Elements
                .Where(element => !element.IsAnnotation &&
                    (!string.IsNullOrWhiteSpace(element.PlanAssetId) ||
                     !string.IsNullOrWhiteSpace(element.PlanPath)))
                .Select(element => new BoardAssetChoice(
                    element.Id,
                    string.IsNullOrWhiteSpace(element.Caption)
                        ? Boards.FindPlan(element)?.Title ??
                          Path.GetFileNameWithoutExtension(element.PlanPath)
                        : element.Caption)));
        }
        return choices;
    }

    /// <summary>
    /// Brings a CityGen export into the project and points the card at it.
    ///
    /// The plan is copied rather than linked, the way a delivered page is. A
    /// card that merely remembered where the file used to be would break the
    /// moment the drawing it came from was renamed, and the user would find out
    /// while assembling a submission.
    /// </summary>
    private void ChooseBoardPlanFile()
    {
        if (boardCanvas.Selected is not { } card)
            return;
        if (string.IsNullOrWhiteSpace(state.ProjectPath))
        {
            SetStatus("Төслийг эхлээд хадгална уу — төлөвлөгөөг төсөл дотор хуулна.");
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Ерөнхий төлөвлөгөөний экспорт сонгох",
            Filter = "CityGen самбарын экспорт (*.erks-citygen-board.json)|*.erks-citygen-board.json",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog() != true)
            return;

        BoardPlanImportResult imported = BoardPlanImportService.Import(
            Boards,
            state.ProjectPath,
            dialog.FileName);
        if (!imported.Succeeded)
        {
            // Refused before it was copied: a project should not end up holding
            // something that fails every time a board is built.
            SetStatus("Төлөвлөгөөг оруулж чадсангүй: " + string.Join("; ", imported.Issues));
            return;
        }

        card.PlanAssetId = imported.Asset!.Id;
        card.PlanPath = "";
        card.AssetItemId = "";
        card.Normalize();
        BoardPlanStorageMaintenance.RemoveUnreferencedFiles(Boards, state.ProjectPath);
        state.SaveProject();
        boardCanvas.Redraw();
        RefreshBoardInspector();
        SetStatus(imported.Created
            ? $"Төлөвлөгөө орлоо: {imported.Asset.Title} ({imported.Asset.ObjectCount} объект)."
            : imported.Refreshed
                ? $"Төлөвлөгөө шинэчлэгдлээ: {imported.Asset.Title}. Түүнийг харуулж буй " +
                  "бүх самбар шинэ зургийг авна."
                : $"Төлөвлөгөө өөрчлөгдөөгүй: {imported.Asset.Title}.");
    }

    /// <summary>
    /// What the card is, in millimetres and in pixels.
    ///
    /// This is the whole of the arrangement with the drawing programs. Studio
    /// does not send them a task; it says plainly how big the card is and what
    /// that needs, and the artwork is prepared to match by hand.
    /// </summary>
    private string DescribeCardSize(BoardElement card)
    {
        int dpi = boardDpiBox.SelectedItem is int chosen ? chosen : BoardCardMeasurements.PrintDpi;
        if (BoardCardMeasurements.Measure(Boards.Resolve(card), dpi) is not { } measured)
            return "Карт торонд багтсангүй.";

        return
            measured.WidthMm.ToString("0.#") + " x " + measured.HeightMm.ToString("0.#") + " мм" +
            Environment.NewLine +
            "харьцаа " + measured.AspectRatio.ToString("0.###") + Environment.NewLine +
            measured.Dpi + " dpi-д " + measured.WidthPixels + " x " + measured.HeightPixels + " пиксел";
    }

    private string DescribeBoardCard(BoardElement card)
    {
        if (card.IsAnnotation)
        {
            string name = card.Kind switch
            {
                BoardElementKinds.Legend => "Тэмдэглэгээ",
                BoardElementKinds.NorthArrow => "Хойд сум",
                BoardElementKinds.ScaleBar => "Масштаб",
                _ => card.Kind,
            };
            return string.IsNullOrWhiteSpace(card.PlanCardElementId) ? name + " (заагаагүй)" : name;
        }
        if (!string.IsNullOrWhiteSpace(card.Caption))
            return card.Caption;
        if (Boards.FindPlan(card) is { } linked)
            return linked.Title;
        if (!string.IsNullOrWhiteSpace(card.PlanPath))
            return Path.GetFileNameWithoutExtension(card.PlanPath);
        ProjectPortfolioItem? asset = FindBoardAsset(card);
        return asset is null ? "Хоосон карт" : asset.Title;
    }

    private ProjectPortfolioItem? FindBoardAsset(BoardElement card) =>
        string.IsNullOrWhiteSpace(card.AssetItemId)
            ? null
            : Portfolio.Items.FirstOrDefault(item => item.Id == card.AssetItemId);

    private List<BoardAssetChoice> BoardAssetChoices()
    {
        var choices = new List<BoardAssetChoice> { new("", "— хоосон байрлуулагч —") };
        choices.AddRange(Portfolio.OrderedVisibleItems()
            .Select(item => new BoardAssetChoice(
                item.Id,
                string.IsNullOrWhiteSpace(item.Title) ? item.RelativePath : item.Title)));
        return choices;
    }

    private void RefreshBoardSummary()
    {
        ProjectBoard? board = SelectedBoard;
        int cards = board?.Elements.Count ?? 0;
        int placeholders = board?.Elements.Count(element => element.IsPlaceholder) ?? 0;
        boardSummary.Text =
            $"Цувралд {Boards.Boards.Count} самбар. Энэ самбарт {cards} карт" +
            (placeholders > 0 ? $", тэдгээрийн {placeholders} нь хоосон байрлуулагч." : ".") +
            (Portfolio.OrderedVisibleItems().Count == 0
                ? " Портфолиод материал алга — эх үүсвэрээс хуудас ирэхэд картад холбогдоно."
                : "");
    }

    private void ApplyBoardSetup()
    {
        if (boardInspectorSuspended)
            return;
        if (double.TryParse(boardWidthBox.Text, out double width) && width > 0)
            Boards.BoardWidthMm = width;
        if (double.TryParse(boardHeightBox.Text, out double height) && height > 0)
            Boards.BoardHeightMm = height;
        if (int.TryParse(boardColumnsBox.Text, out int columns) && columns > 0)
            Boards.Grid.Columns = columns;
        if (int.TryParse(boardRowsBox.Text, out int rows) && rows > 0)
            Boards.Grid.Rows = rows;
        if (double.TryParse(boardGutterBox.Text, out double gutter) && gutter >= 0)
        {
            Boards.Grid.ColumnGutterMm = gutter;
            Boards.Grid.RowGutterMm = gutter;
        }
        if (double.TryParse(boardMarginBox.Text, out double margin) && margin >= 0)
        {
            Boards.Grid.MarginLeftMm = margin;
            Boards.Grid.MarginTopMm = margin;
            Boards.Grid.MarginRightMm = margin;
            Boards.Grid.MarginBottomMm = margin;
        }

        Boards.Normalize();
        HoldCardsInsideTheGrid();
        state.SaveProject();
        RefreshBoards();
    }

    /// <summary>
    /// A grid made smaller can leave a card reaching past its last column. The
    /// card is pulled back rather than left in a place the board cannot draw,
    /// because the writer would then refuse it and the user would see a card
    /// vanish from the printed sheet without being told why.
    /// </summary>
    private void HoldCardsInsideTheGrid()
    {
        foreach (ProjectBoard board in Boards.Boards)
            BoardGridFitting.HoldInside(Boards.Grid, board.Elements);
    }

    private void ApplyBoardInspector()
    {
        if (boardInspectorSuspended || boardCanvas.Selected is not { } card)
            return;

        if (boardCardKindBox.SelectedItem is PortfolioLayoutChoice kind)
            card.Kind = kind.Value;
        if (boardAssetBox.SelectedItem is BoardAssetChoice asset)
            card.AssetItemId = asset.ItemId;
        if (boardPlanCardBox.SelectedItem is BoardAssetChoice plan)
            card.PlanCardElementId = plan.ItemId;
        if (boardCardLayoutBox.SelectedItem is PortfolioLayoutChoice layout)
            card.Layout = layout.Value;
        card.IsConfirmed = boardConfirmCheck.IsChecked == true;
        card.Caption = boardCardCaptionBox.Text.Trim();
        card.Normalize();
        state.SaveProject();
        boardCanvas.Redraw();
        RefreshBoardSummary();
    }

    private void AddBoard()
    {
        Boards.Boards.Add(NewBoard());
        Boards.Normalize();
        state.SaveProject();
        RefreshBoards();
        boardList.SelectedIndex = boardList.Items.Count - 1;
    }

    private ProjectBoard NewBoard() => new()
    {
        Code = "A" + (Boards.Boards.Count + 1),
        Order = Boards.Boards.Count + 1,
    };

    private void RemoveBoard()
    {
        if (SelectedBoard is not { } board)
            return;
        if (MessageBox.Show(
                $"«{DescribeBoard(board)}» самбарыг устгах уу?",
                "Самбар устгах",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        Boards.Boards.Remove(board);
        Boards.Normalize();
        state.SaveProject();
        RefreshBoards();
    }

    private void AddBoardCard()
    {
        if (SelectedBoard is not { } board)
            return;

        // Placed at the first row, a third of the grid wide: a starting shape
        // to drag from rather than a guess at what the card is for.
        var element = new BoardElement
        {
            Column = 0,
            Row = 0,
            ColumnSpan = Math.Max(1, Boards.Grid.Columns / 3),
            RowSpan = Math.Max(1, Boards.Grid.Rows / 3),
            ZOrder = board.Elements.Count,
        };
        element.Normalize();
        board.Elements.Add(element);
        state.SaveProject();
        boardCanvas.Show(Boards, board);
        boardCanvas.Select(element);
    }

    private void RemoveBoardCard()
    {
        if (SelectedBoard is not { } board || boardCanvas.Selected is not { } card)
            return;
        board.Elements.Remove(card);
        state.SaveProject();
        boardCanvas.Select(null);
        boardCanvas.Show(Boards, board);
        RefreshBoardInspector();
    }

    private void CopyBoardCardSize()
    {
        if (boardCanvas.Selected is not { } card)
            return;
        try
        {
            Clipboard.SetText(DescribeCardSize(card).Replace("\n", "  ·  "));
            SetStatus("Картын хэмжээ хуулагдлаа.");
        }
        catch (Exception exception)
        {
            SetStatus("Хуулж чадсангүй: " + exception.Message);
        }
    }

    private void BuildBoardPdf()
    {
        if (!state.HasOpenProject)
            return;
        Boards.Normalize();
        var boards = new List<BoardBuildBoard>();
        foreach (ProjectBoard board in Boards.OrderedBoards())
        {
            boards.Add(new BoardBuildBoard(
                board.Code,
                board.Title,
                board.OrderedVisibleElements().Select(ToBuildCard).ToList()));
        }

        string outputPath = Path.Combine(
            Path.GetDirectoryName(state.ProjectPath) ?? Directory.GetCurrentDirectory(),
            "sambar.pdf");
        try
        {
            // 🔴 THE CEILING, BEFORE THE WRITER. The board places raster the same
            // way the album and the portfolio do, and until now it was the one of the
            // three that never asked how many pixels a card could use. A card also shows
            // only a FRACTION of its source, so the crop goes to the rule with it.
            (IReadOnlyList<BoardBuildBoard> Boards, BoardRasterPreparation Did) prepared =
                StudioBoardRasterPreparer.Prepare(
                    boards,
                    state.ProjectPath,
                    Boards.Grid,
                    Boards.BoardWidthMm,
                    Boards.BoardHeightMm);

            BoardBuildResult result = BoardPdfWriter.Build(new BoardBuildRequest(
                string.IsNullOrWhiteSpace(Boards.Title) ? "Самбар" : Boards.Title,
                outputPath,
                Boards.BoardWidthMm,
                Boards.BoardHeightMm,
                Boards.Grid,
                prepared.Boards));
            Boards.LastPdfPath = result.OutputPath;
            Boards.LastBuiltAtUtc = DateTimeOffset.UtcNow;
            state.SaveProject();

            string ceiling = "";
            if (prepared.Did.PreparedCount > 0)
                ceiling += $" {prepared.Did.PreparedCount} зураг {AlbumRasterRule.DotsPerInch:0} dpi-д бууруулсан.";
            if (prepared.Did.FailedCount > 0)
                ceiling += $" {prepared.Did.FailedCount} зураг бэлтгэгдээгүй тул эх хэмжээгээр орсон.";
            if (prepared.Did.RemovedCount > 0)
                ceiling += $" Хуучин бэлтгэл {prepared.Did.RemovedCount} файл чөлөөлөгдсөн.";

            SetStatus(result.Warnings.Count == 0
                ? $"Самбар үүслээ: {result.PageCount} хуудас.{ceiling}"
                : $"Самбар үүслээ ({result.PageCount} хуудас), " +
                  $"{result.Warnings.Count} анхааруулгатай: {result.Warnings[0]}{ceiling}");
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            SetStatus("Самбар үүсгэсэнгүй: " + exception.Message);
        }
    }

    private BoardBuildCard ToBuildCard(BoardElement element)
    {
        ProjectPortfolioItem? asset = FindBoardAsset(element);
        (double cropX, double cropY, double cropWidth, double cropHeight) =
            BoardCardContent.ResolveCrop(element, asset);
        // A project with no path on disk cannot resolve its own files, so the
        // card falls back to being a placeholder rather than to a broken path:
        // the board still builds and the empty card says what is missing.
        string projectPath = state.ProjectPath ?? "";
        return new BoardBuildCard(
            element.Layout,
            element.Caption,
            asset is null || projectPath.Length == 0
                ? ""
                : ProjectWorkspacePaths.ResolveInsideProject(projectPath, asset.RelativePath),
            asset?.SourcePageNumber ?? 1,
            element.Column,
            element.ColumnSpan,
            element.Row,
            element.RowSpan,
            PlanPath: ResolveBoardPlanPath(element),
            Id: element.Id,
            Kind: ToBuildKind(element.Kind),
            PlanCardId: element.PlanCardElementId,
            IsConfirmed: element.IsConfirmed,
            CropX: cropX,
            CropY: cropY,
            CropWidth: cropWidth,
            CropHeight: cropHeight,
            FocalPointX: element.FocalPointX,
            FocalPointY: element.FocalPointY,
            WidthMm: element.WidthMm,
            HeightMm: element.HeightMm);
    }

    /// <summary>
    /// Where the card's plan actually is. The project's own copy when it has
    /// one, and otherwise the path a card made before the plans were brought
    /// into the project still remembers - so such a card keeps its drawing
    /// rather than quietly losing it.
    /// </summary>
    private string ResolveBoardPlanPath(BoardElement element)
    {
        ProjectBoardPlanAsset? plan = Boards.FindPlan(element);
        if (plan is null)
            return element.PlanPath;
        string projectPath = state.ProjectPath ?? "";
        return projectPath.Length == 0
            ? ""
            : ProjectWorkspacePaths.ResolveInsideProject(projectPath, plan.RelativePath);
    }

    private static string ToBuildKind(string kind) => kind switch
    {
        BoardElementKinds.Legend => BoardBuildCardKinds.Legend,
        BoardElementKinds.NorthArrow => BoardBuildCardKinds.NorthArrow,
        BoardElementKinds.ScaleBar => BoardBuildCardKinds.ScaleBar,
        _ => BoardBuildCardKinds.Content,
    };

    private void OpenBoardPdf()
    {
        string path = Boards.LastPdfPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            SetStatus("Самбарын PDF хараахан үүсээгүй байна.");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            SetStatus("Нээж чадсангүй: " + exception.Message);
        }
    }

    /// <summary>
    /// A visual package has arrived. Its assets join the pool the boards draw
    /// from, and whatever could not be used is said out loud - a delivery that
    /// landed and did nothing, with no error and no notice, is the failure this
    /// project keeps finding.
    /// </summary>
    private void OnVisualPackageProcessed(VisualPackageArrival arrival)
    {
        if (!state.HasOpenProject || string.IsNullOrWhiteSpace(state.ProjectPath))
            return;

        if (!arrival.Result.IsLoaded)
        {
            SetStatus(
                "Визуал багцыг хүлээж авсангүй: " + string.Join("; ", arrival.Result.Issues));
            return;
        }

        VisualPackageImportResult imported = VisualPackageImportService.Import(
            state.Project,
            state.ProjectPath,
            arrival.Result,
            arrival.PackageFolder,
            arrival.SourceId);
        if (!imported.BroughtAnything && imported.Issues.Count == 0)
            return;

        state.SaveProject();
        if (activePage == StudioPage.Boards)
            RefreshBoards();
        else if (activePage == StudioPage.Portfolio)
            RefreshPortfolio();

        SetStatus(DescribeVisualArrival(imported));
    }

    private static string DescribeVisualArrival(VisualPackageImportResult imported)
    {
        var parts = new List<string>();
        if (imported.CreatedItemCount > 0)
            parts.Add($"{imported.CreatedItemCount} шинэ визуал");
        if (imported.UpdatedItemCount > 0)
            parts.Add($"{imported.UpdatedItemCount} визуал шинэчлэгдсэн");
        string arrived = parts.Count == 0
            ? "Визуал багц ирлээ"
            : "Визуал багц ирлээ: " + string.Join(", ", parts);
        return imported.Issues.Count == 0
            ? arrived + "."
            : $"{arrived}. {imported.Issues.Count} зүйл ашиглагдсангүй: {imported.Issues[0]}";
    }

    private static string DescribeBoard(ProjectBoard board) =>
        string.IsNullOrWhiteSpace(board.Title)
            ? (string.IsNullOrWhiteSpace(board.Code) ? "Самбар" : board.Code)
            : $"{board.Code} {board.Title}".Trim();

    private sealed record BoardRow(string Id, string Label);

    private sealed record BoardAssetChoice(string ItemId, string Label);
}
