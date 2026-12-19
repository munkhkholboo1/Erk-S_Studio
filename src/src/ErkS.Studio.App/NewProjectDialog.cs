using System.Windows;
using System.Windows.Controls;
using ErkS.Platform.Core;
using ErkS.Platform.Core.ProjectTypes;

namespace ErkS.Studio;

internal sealed class NewProjectDialog : Window
{
    private readonly IReadOnlyList<StudioCloudOrganization> organizations;
    private readonly ComboBox organizationBox = new();
    private readonly TextBlock organizationDetails = new()
    {
        Foreground = StudioTheme.MutedTextBrush,
        TextWrapping = TextWrapping.Wrap,
        LineHeight = 19,
    };
    private readonly TextBox codeBox = new();
    private readonly TextBox nameBox = new();
    private readonly ComboBox projectTypeBox = new();
    private readonly ComboBox stageBox = new();
    private readonly ComboBox clientTypeBox = new();
    private readonly TextBox clientNameBox = new();
    private Grid? clientNameRow;
    private TextBlock? clientNameLabel;
    private readonly TextBox clientEmailBox = new();
    private readonly TextBox siteAddressBox = new();
    private readonly TextBox descriptionBox = new()
    {
        AcceptsReturn = true,
        MinHeight = 72,
        TextWrapping = TextWrapping.Wrap,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };
    private readonly Button createButton;
    private readonly TextBlock locationHint = new() { Text = "Хадгалах газраа сонгоно уу", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = StudioTheme.WarningBrush, VerticalAlignment = VerticalAlignment.Center };
    private readonly RadioButton computerChoice;
    private readonly RadioButton cloudChoice;
    private readonly string cloudRefusal;
    private readonly List<UIElement> cloudRows = [];

    /// <summary>Where the person said it is kept. Nothing is chosen for them: until they say, there is no project.</summary>
    public ProjectStorage? Location =>
        computerChoice.IsChecked == true ? ProjectStorage.ThisComputer : cloudChoice.IsChecked == true ? ProjectStorage.Cloud : null;

    private OrganizationOption? SelectedOption => organizationBox.SelectedItem as OrganizationOption;
    private IStudioProjectTypeDefinition? SelectedProjectType => projectTypeBox.SelectedItem as IStudioProjectTypeDefinition;
    private StudioProjectStageDefinition? SelectedStage => stageBox.SelectedItem as StudioProjectStageDefinition;
    public StudioCloudOrganization? SelectedOrganization => SelectedOption?.Organization;

    public ProjectCreationRequest CreationRequest
    {
        get
        {
            OrganizationOption? organization = Location == ProjectStorage.Cloud ? SelectedOption : null;
            return new ProjectCreationRequest
            {
                Code = codeBox.Text.Trim(),
                Name = nameBox.Text.Trim(),
                Description = descriptionBox.Text.Trim(),
                ProjectType = SelectedProjectType?.Id ?? BuildingDesignProjectType.TypeId,
                InitialStageType = SelectedStage?.Id ?? "model-design",
                InitialStageName = SelectedStage?.Label ?? "Загвар зураг",
                Channel = ProjectCreationChannels.Studio,
                InitiatorType = organization is null ? ProjectInitiatorTypes.Unknown : ProjectInitiatorTypes.DesignOrganization,
                InitiatorOrganizationId = organization?.OrganizationId ?? "",
                InitiatorOrganizationName = organization?.LegalName ?? "",
                ClientType = (clientTypeBox.SelectedItem as ClientTypeOption)?.Value ??
                    ProjectClientTypes.Citizen,
                ClientName = clientNameBox.Text.Trim(),
                ClientEmail = clientEmailBox.Text.Trim(),
                SiteAddress = siteAddressBox.Text.Trim(),
            };
        }
    }

    private readonly Func<StudioCloudOrganization, System.Windows.Media.ImageSource?>? logoResolver;

    public NewProjectDialog(
        IReadOnlyList<StudioCloudOrganization> organizations,
        Func<StudioCloudOrganization, System.Windows.Media.ImageSource?>? logoResolver = null,
        string cloudRefusal = "")
    {
        this.cloudRefusal = cloudRefusal;
        this.logoResolver = logoResolver;
        this.organizations = organizations
            .Where(StudioOrganizationAccessPolicy.CanCreateDesignProject)
            .GroupBy(item => item.OrganizationId, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(OrganizationDisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        Title = "Шинэ төсөл";
        Width = 720;
        Height = 800;
        MinWidth = 620;
        MinHeight = 610;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        codeBox.Text = $"STUDIO-{DateTime.Now:yyyyMMdd-HHmm}";
        organizationBox.SelectionChanged += (_, _) => RefreshOrganizationDetails();
        projectTypeBox.ItemsSource = StudioProjectTypeRegistry.All;
        projectTypeBox.DisplayMemberPath = nameof(IStudioProjectTypeDefinition.Label);
        projectTypeBox.SelectionChanged += (_, _) => RefreshStageOptions();
        projectTypeBox.SelectedItem = StudioProjectTypeRegistry.Resolve(BuildingDesignProjectType.TypeId);
        clientTypeBox.ItemsSource = new[]
        {
            new ClientTypeOption("Иргэн", ProjectClientTypes.Citizen),
            new ClientTypeOption("Байгууллага", ProjectClientTypes.Organization),
            new ClientTypeOption("Төрийн байгууллага", ProjectClientTypes.GovernmentAuthority),
        };
        clientTypeBox.SelectionChanged += (_, _) => RefreshClientNameEditor();
        clientTypeBox.SelectedIndex = 0;
        TextSearch.SetTextPath(organizationBox, nameof(OrganizationOption.SearchText));
        organizationBox.ItemTemplate = CreateOrganizationOptionTemplate();
        computerChoice = LocationCard(StudioIcons.Computer, "Энэ компьютер", false,
            "Зөвхөн энэ компьютерт хадгална", "Интернэтгүй ажиллана", "Бусадтай хуваалцахгүй");
        cloudChoice = cloudRefusal.Length > 0
            ? LocationCard(StudioIcons.Cloud, "Үүлэн", true, cloudRefusal)
            : LocationCard(StudioIcons.Cloud, "Үүлэн", true, "Erk-S үүлэнд хадгална", "Бусадтай хамтран ажиллана", "Офлайнд засаад, дараа нь илгээнэ");
        cloudChoice.IsEnabled = cloudRefusal.Length == 0;
        computerChoice.Checked += (_, _) => RefreshLocation();
        cloudChoice.Checked += (_, _) => RefreshLocation();
        createButton = StudioWidgets.CreatePrimaryButton("Үүсгэх");
        createButton.IsDefault = true;
        createButton.Click += (_, _) => Accept();
        StudioTheme.Apply(this);
        Content = BuildContent();
        RefreshClientNameEditor();

        RefreshOrganizationOptions();
    }

    private UIElement BuildContent()
    {
        var root = new DockPanel { Margin = new Thickness(18) };
        var bottom = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var cancel = StudioWidgets.CreateButton("Цуцлах");
        cancel.IsCancel = true;
        cancel.Click += (_, _) => DialogResult = false;
        actions.Children.Add(cancel);
        actions.Children.Add(createButton);
        DockPanel.SetDock(actions, Dock.Right);
        bottom.Children.Add(actions);
        bottom.Children.Add(locationHint);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        var form = new StackPanel { MaxWidth = 760 };
        form.Children.Add(StudioWidgets.CreateTitle("Шинэ төсөл"));
        form.Children.Add(StudioWidgets.CreateFormRow("Төслийн нэр", nameBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Төслийн код", codeBox));
        form.Children.Add(new TextBlock { Text = "Хаана хадгалах вэ?", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = StudioTheme.TextBrush, Margin = new Thickness(0, 12, 0, 3) });
        form.Children.Add(StudioWidgets.CreateHint("Заавал сонгоно, сонгоогүй бол «Үүсгэх» идэвхжихгүй."));
        var places = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(-7, 10, -7, 14) };
        places.Children.Add(computerChoice);
        places.Children.Add(cloudChoice);
        form.Children.Add(places);
        cloudRows.Add(StudioWidgets.CreateFormRow("Үүсгэгч байгууллага", organizationBox));
        cloudRows.Add(StudioWidgets.CreateFormRow("Эрхийн мэдээлэл", BuildOrganizationDetails()));
        foreach (UIElement row in cloudRows)
            form.Children.Add(row);
        form.Children.Add(StudioWidgets.CreateFormRow("Төслийн төрөл", projectTypeBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Үе шат", stageBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Захиалагчийн төрөл", clientTypeBox));
        clientNameRow = StudioWidgets.CreateFormRow("Захиалагчийн нэр", clientNameBox);
        clientNameLabel = clientNameRow.Children.OfType<TextBlock>().FirstOrDefault();
        form.Children.Add(clientNameRow);
        form.Children.Add(StudioWidgets.CreateFormRow("Захиалагчийн и-мэйл", clientEmailBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Төслийн хаяг", siteAddressBox));
        form.Children.Add(StudioWidgets.CreateFormRow("Товч мэдээлэл", descriptionBox));
        root.Children.Add(StudioWidgets.CreateScrollHost(form));
        return root;
    }

    private UIElement BuildOrganizationDetails() => new Border
    {
        Background = StudioTheme.PanelBrush,
        BorderThickness = new Thickness(0),
        CornerRadius = new CornerRadius(StudioTheme.CornerRadius),
        Padding = new Thickness(12, 9, 12, 9),
        MinHeight = 58,
        Child = organizationDetails,
    };

    private void RefreshLocation()
    {
        bool cloud = Location == ProjectStorage.Cloud;
        foreach (UIElement row in cloudRows)
            row.Visibility = cloud ? Visibility.Visible : Visibility.Collapsed;
        locationHint.Visibility = Location is null ? Visibility.Visible : Visibility.Hidden;
        createButton.IsEnabled = Location is not null && (!cloud || SelectedOption is not null);
    }

    private static RadioButton LocationCard(string icon, string title, bool cloud, params string[] lines)
    {
        var tile = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(7),
            Background = StudioTheme.PanelRaisedBrush,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10),
            Child = new StudioIcon(icon, 20) { Foreground = cloud ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x7C, 0xC4, 0xF0)) : StudioTheme.TextBrush },
        };
        StudioIcon.SetMonochrome(tile, true);
        var words = new StackPanel();
        words.Children.Add(tile);
        words.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = StudioTheme.TextBrush, Margin = new Thickness(0, 0, 0, 5) });
        foreach (string line in lines)
            words.Children.Add(new TextBlock { Text = line, FontSize = 12, Foreground = StudioTheme.MutedTextBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) });
        var card = new RadioButton { Content = words, GroupName = "project-location", Margin = new Thickness(7, 0, 7, 0), Style = LocationCardStyle };
        System.Windows.Automation.AutomationProperties.SetName(card, title);
        return card;
    }

    private static readonly Style LocationCardStyle = (Style)System.Windows.Markup.XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="RadioButton">
          <Setter Property="Cursor" Value="Hand"/><Setter Property="FocusVisualStyle" Value="{x:Null}"/>
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="RadioButton">
            <Border x:Name="B" CornerRadius="10" BorderThickness="1.4" BorderBrush="#5E6778" Background="#0F131A" Padding="16,15,14,13" MinHeight="150">
              <Grid><ContentPresenter/>
                <Grid Width="18" Height="18" HorizontalAlignment="Right" VerticalAlignment="Top">
                  <Ellipse x:Name="R" Stroke="#5E6778" StrokeThickness="1.6"/><Ellipse x:Name="D" Width="9" Height="9" Fill="#F07030" Visibility="Hidden"/></Grid></Grid></Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="B" Property="BorderBrush" Value="#A8AFBC"/></Trigger>
              <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="B" Property="BorderBrush" Value="#ECEFF4"/></Trigger>
              <Trigger Property="IsChecked" Value="True"><Setter TargetName="B" Property="BorderBrush" Value="#F07030"/><Setter TargetName="B" Property="Background" Value="#222834"/><Setter TargetName="R" Property="Stroke" Value="#F07030"/><Setter TargetName="D" Property="Visibility" Value="Visible"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter TargetName="B" Property="Opacity" Value="0.5"/></Trigger>
            </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
        </Style>
        """);

    private void RefreshStageOptions()
    {
        IStudioProjectTypeDefinition type = SelectedProjectType ??
            StudioProjectTypeRegistry.Resolve(BuildingDesignProjectType.TypeId);
        StudioProjectStageDefinition[] stages = type.Stages
            .Where(item => item.EnabledForNewProject)
            .ToArray();
        stageBox.ItemsSource = stages;
        stageBox.DisplayMemberPath = nameof(StudioProjectStageDefinition.Label);
        stageBox.SelectedItem = type.Id.Equals(BuildingDesignProjectType.TypeId, StringComparison.OrdinalIgnoreCase)
            ? stages.FirstOrDefault(item => item.Id.Equals("model-design", StringComparison.OrdinalIgnoreCase))
            : stages.FirstOrDefault();
        if (stageBox.SelectedIndex < 0)
            stageBox.SelectedIndex = 0;
    }

    private void RefreshClientNameEditor()
    {
        string clientType = (clientTypeBox.SelectedItem as ClientTypeOption)?.Value ??
            ProjectClientTypes.Citizen;
        if (clientNameLabel is not null)
            clientNameLabel.Text = ProjectClientTypes.ClientNameFieldLabel(clientType);
        clientNameBox.ToolTip = ProjectClientTypes.ShowsDirectClientName(clientType)
            ? "Захиалагч иргэний овог, нэр"
            : "Нүүр хуудас болон төслийн мэдээлэлд бичигдэх байгууллагын нэр";
    }

    private void RefreshOrganizationOptions()
    {
        OrganizationOption[] options = organizations
            .Select(item => new OrganizationOption(item, logoResolver?.Invoke(item)))
            .ToArray();
        organizationBox.ItemsSource = options;
        organizationBox.SelectedIndex = options.Length > 0 ? 0 : -1;
        organizationBox.IsEnabled = options.Length > 0;
        RefreshOrganizationDetails();
        RefreshLocation();
    }

    private void RefreshOrganizationDetails()
    {
        OrganizationOption? option = SelectedOption;
        if (option is null)
        {
            organizationDetails.Text =
                "Таны бүртгэлд админ эрхтэй зураг төслийн байгууллага алга.";
            return;
        }

        StudioCloudOrganization organization = option.Organization!;
        string role = string.IsNullOrWhiteSpace(organization.CurrentUserRole)
            ? "Гишүүний эрх"
            : organization.CurrentUserRole;
        string displayName = OrganizationDisplayName(organization);
        string legalName = OrganizationLegalName(organization);
        var lines = new List<string> { displayName };
        if (!displayName.Equals(legalName, StringComparison.OrdinalIgnoreCase))
            lines.Add("Хуулийн нэр: " + legalName);
        lines.Add(string.Join("  ·  ", organization.Status, role));
        organizationDetails.Text = string.Join(Environment.NewLine, lines);
    }

    private void Accept()
    {
        ProjectCreationRequest request = CreationRequest;
        if (string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.Name))
        {
            ShowRequiredMessage("Төслийн код болон нэрийг бөглөнө үү.");
            return;
        }
        if (Location is null)
            return;
        bool cloud = Location == ProjectStorage.Cloud;
        if (cloud && (string.IsNullOrWhiteSpace(request.InitiatorOrganizationId) || SelectedOption is null))
        {
            ShowRequiredMessage("Төсөл үүсгэх байгууллагаа сонгоно уу.");
            return;
        }
        if (cloud && string.IsNullOrWhiteSpace(request.ClientName))
        {
            ShowRequiredMessage(ProjectClientTypes.ClientNameFieldLabel(request.ClientType) + "-ийг оруулна уу.");
            clientNameBox.Focus();
            return;
        }
        DialogResult = true;
    }

    private void ShowRequiredMessage(string message) => StudioMessageDialog.Show(
        this,
        message,
        "Erk-S Studio",
        MessageBoxButton.OK,
        MessageBoxImage.Information);

    private static TextBox ReadOnlyValue(string value) => new()
    {
        Text = value,
        IsReadOnly = true,
        IsTabStop = false,
    };

    private static string OrganizationDisplayName(StudioCloudOrganization? organization)
    {
        if (organization is null)
            return "";
        if (!string.IsNullOrWhiteSpace(organization.DisplayName))
            return organization.DisplayName.Trim();
        if (!string.IsNullOrWhiteSpace(organization.LegalName))
            return organization.LegalName.Trim();
        return organization.ShortName.Trim();
    }

    private static string OrganizationLegalName(StudioCloudOrganization? organization)
    {
        if (organization is null)
            return "";
        return string.IsNullOrWhiteSpace(organization.LegalName)
            ? OrganizationDisplayName(organization)
            : organization.LegalName.Trim();
    }

    private sealed record ClientTypeOption(string Label, string Value)
    {
        public override string ToString() => Label;
    }

    private static DataTemplate CreateOrganizationOptionTemplate()
    {
        var root = new FrameworkElementFactory(typeof(StackPanel));
        root.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        root.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 3, 0, 3));

        var crest = new FrameworkElementFactory(typeof(Grid));
        crest.SetValue(FrameworkElement.WidthProperty, 34d);
        crest.SetValue(FrameworkElement.HeightProperty, 34d);
        crest.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        StudioOrganizationCrest.AppendTo(
            crest,
            nameof(OrganizationOption.Initials),
            nameof(OrganizationOption.LogoSource),
            size: 34d);
        root.AppendChild(crest);

        var name = new FrameworkElementFactory(typeof(TextBlock));
        name.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(OrganizationOption.DisplayName)));
        name.SetValue(TextBlock.FontSizeProperty, 13d);
        name.SetValue(TextBlock.ForegroundProperty, StudioTheme.TextBrush);
        name.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        name.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        name.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 4, 0));
        root.AppendChild(name);

        return new DataTemplate(typeof(OrganizationOption)) { VisualTree = root };
    }

    /// <summary>
    /// One organization the signed-in account may create a project for. The
    /// crest is shown so the choice reads as the organization itself rather
    /// than as a line of text.
    /// </summary>
    private sealed record OrganizationOption(
        StudioCloudOrganization Organization,
        System.Windows.Media.ImageSource? LogoSource = null)
    {
        public string OrganizationId => Organization.OrganizationId;
        public string DisplayName => OrganizationDisplayName(Organization);
        public string Initials => StudioOrganizationCrest.Initials(DisplayName);
        public System.Windows.Visibility InitialsVisibility => LogoSource is null
            ? System.Windows.Visibility.Visible
            : System.Windows.Visibility.Collapsed;
        public string LegalName => OrganizationLegalName(Organization);
        public string SearchText => string.Join(
            " ",
            OrganizationDisplayName(Organization),
            Organization.LegalName,
            Organization.DisplayName,
            Organization.ShortName);

        public override string ToString() => OrganizationDisplayName(Organization);
    }
}
