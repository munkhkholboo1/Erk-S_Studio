using System.IO;
using ErkS.Platform.Core;

namespace ErkS.Studio;

internal sealed partial class ShellView
{
    /// <summary>
    /// «atd-add»: the project page's «Засварлах» → «АТД-ийн хуулбар нэмэх» →
    /// «Хадгалах» with the files given instead of the file dialog - the same
    /// store, the same draft list and the same save as the buttons. No argument
    /// reports the attached ATD files.
    /// </summary>
    private async Task<StudioBridgeResponse> BridgeAtdAddAsync(StudioBridgeRequest request)
    {
        if (!state.HasOpenProject)
            return StudioBridgeProtocol.Refuse(request.Id, "no_project", "Нээлттэй төсөл алга. Эхлээд «open-project».");
        object Current() => ApprovedAtdDocuments(state.Project.Foundation.PlanningTask.Documents)
            .Select(document => new
            {
                title = document.Title,
                file = document.OriginalFileName,
                pages = document.PageCount,
                available = document.IsAvailable,
                cloud = document.CloudSyncStatus,
            })
            .ToList();
        string? files = request.Arg("file");
        if (string.IsNullOrWhiteSpace(files))
            return StudioBridgeProtocol.Accept(request.Id, Current());

        List<string> paths = files.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        string? missing = paths.FirstOrDefault(path => !File.Exists(path));
        if (missing is not null)
            return StudioBridgeProtocol.Refuse(request.Id, "file_missing", "Файл олдсонгүй: " + missing);

        BeginFoundationEdit(focusProjectName: false);
        if (!foundationEditMode)
            return StudioBridgeProtocol.Refuse(request.Id, "not_editable", statusText.Text);
        int before = ApprovedAtdDocuments(state.Project.Foundation.PlanningTask.Documents).Count();
        AddAtdDocumentFiles(paths);
        RefreshAtdDocumentList();
        RefreshFoundationEditUi();
        await SaveFoundationChangesAsync();
        if (foundationEditMode)
        {
            string reason = statusText.Text;
            CancelFoundationEdit();
            return StudioBridgeProtocol.Refuse(request.Id, "save_failed", reason);
        }
        return StudioBridgeProtocol.Accept(
            request.Id,
            Current(),
            ApprovedAtdDocuments(state.Project.Foundation.PlanningTask.Documents).Count() > before
                ? statusText.Text
                : "АТД нэмэгдсэнгүй: " + statusText.Text);
    }
}
