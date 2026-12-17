using ErkS.Platform.Core.ProjectTypes;

namespace ErkS.Studio;

internal sealed partial class ShellView
{
    /// <summary>
    /// «project-info»: the project page's «Засварлах» → «Хадгалах» for the
    /// corner table's ciphers - the same edit mode and the same save as the
    /// buttons. No argument reports the current values.
    /// </summary>
    private async Task<StudioBridgeResponse> BridgeProjectInfoAsync(StudioBridgeRequest request)
    {
        if (!state.HasOpenProject)
            return StudioBridgeProtocol.Refuse(request.Id, "no_project", "Нээлттэй төсөл алга. Эхлээд «open-project».");
        string? general = request.Arg("general-cipher");
        string? technical = request.Arg("technical-cipher");
        string? name = request.Arg("name");
        string? stage = request.Arg("stage");
        object Current() => new
        {
            generalCipher = state.Project.Identity.GeneralDesignCipher ?? "",
            technicalCipher = state.Project.Identity.TechnicalDesignCipher ?? "",
            name = state.Project.Identity.Name ?? "",
            stage = state.Project.Identity.StageCode ?? "",
            stageName = state.Project.Identity.StageName ?? "",
        };
        if (general is null && technical is null && name is null && stage is null)
            return StudioBridgeProtocol.Accept(request.Id, Current());

        BeginFoundationEdit(focusProjectName: false);
        if (!foundationEditMode)
            return StudioBridgeProtocol.Refuse(request.Id, "not_editable", statusText.Text);
        if (general is not null)
            generalDesignCipherBox.Text = general.Trim();
        if (technical is not null)
            technicalDesignCipherBox.Text = technical.Trim();
        if (name is not null)
            projectNameBox.Text = name.Trim();
        if (stage is not null)
        {
            // The page's own «Үе шат» box, offered only while the page offers it.
            List<StudioProjectStageDefinition> offered =
                (projectStageBox.ItemsSource as IEnumerable<StudioProjectStageDefinition> ?? []).ToList();
            StudioProjectStageDefinition? chosen = offered.FirstOrDefault(item =>
                item.Id.Equals(stage.Trim(), StringComparison.OrdinalIgnoreCase) ||
                item.Label.Equals(stage.Trim(), StringComparison.CurrentCultureIgnoreCase));
            if (chosen is null || !projectStageBox.IsEnabled)
            {
                CancelFoundationEdit();
                return chosen is null
                    ? StudioBridgeProtocol.Refuse(request.Id, "bad_stage", "stage=: " + string.Join(", ", offered.Select(item => $"{item.Id} ({item.Label})")))
                    : StudioBridgeProtocol.Refuse(request.Id, "stage_locked", projectStageBox.ToolTip as string ?? "Үе шатыг солих боломжгүй.");
            }
            projectStageBox.SelectedItem = chosen;
        }
        await SaveFoundationChangesAsync();
        if (foundationEditMode)
        {
            string reason = statusText.Text;
            CancelFoundationEdit();
            return StudioBridgeProtocol.Refuse(request.Id, "save_failed", reason);
        }
        return StudioBridgeProtocol.Accept(request.Id, Current(), statusText.Text);
    }
}
