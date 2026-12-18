using System.IO;
using ErkS.Platform.Core;

namespace ErkS.Studio;

internal sealed partial class ShellView
{
    /// <summary>
    /// company-doc: «Компани» › the open project's design company › Засварлах › «Гэрчилгээ / Тусгай зөвшөөрөл нэмэх» +
    /// «Хадгалах» -- the same calls as the buttons, so the copy goes to the company library and to Cloud for every member.
    /// </summary>
    private async Task<StudioBridgeResponse> BridgeCompanyDocAsync(StudioBridgeRequest request)
    {
        if (!state.HasOpenProject)
            return StudioBridgeProtocol.Refuse(request.Id, "no_project", "Нээлттэй төсөл алга. Эхлээд «open-project».");
        string kind = (request.Arg("kind") ?? "").Trim().ToLowerInvariant();
        string category = kind switch
        {
            "registration" or "certificate" or "гэрчилгээ" => ProjectDocumentCategories.CompanyRegistrationCertificate,
            "license" or "licence" or "тусгай зөвшөөрөл" => ProjectDocumentCategories.CompanyDesignLicense,
            _ => "",
        };
        if (category.Length == 0)
            return StudioBridgeProtocol.Refuse(request.Id, "bad_kind", "kind=registration|license");
        List<string> paths = (request.Arg("file") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (paths.Count == 0)
            return StudioBridgeProtocol.Refuse(request.Id, "no_file", "file=<pdf|png|jpg>[;<файл>…]");
        string? missing = paths.FirstOrDefault(path => !File.Exists(path));
        if (missing is not null)
            return StudioBridgeProtocol.Refuse(request.Id, "file_missing", "Файл олдсонгүй: " + missing);

        // the company page as a person opens it: the catalogue loaded from Cloud first, the project's company selected
        string orgId = state.Project.Foundation.DesignCompany.OrganizationId;
        if (!companyEntries.Any(item => item.Profile.OrganizationId.Equals(orgId, StringComparison.OrdinalIgnoreCase)))
            await RefreshCompaniesAsync(forceCloud: true);
        OpenCompanyLibraryForProject();
        if (selectedCompanyEntry is null)
            return StudioBridgeProtocol.Refuse(request.Id, "no_company", "Төслийн зураг төсөл боловсруулагч байгууллага сонгогдоогүй байна.");
        if (!selectedCompanyEntry.CanManage)
            return StudioBridgeProtocol.Refuse(request.Id, "not_manager", "Энэ байгууллагын мэдээллийг засах эрхгүй байна.");
        BeginCompanyEdit();
        if (companyEditorMode == CompanyEditorMode.View)
            return StudioBridgeProtocol.Refuse(request.Id, "not_editable", statusText.Text);
        List<ProjectFileReference> target = category == ProjectDocumentCategories.CompanyRegistrationCertificate
            ? companyRegistrationDocumentDrafts
            : companyLicenseDocumentDrafts;
        int before = target.Count;
        AddCompanyDocuments(category, paths);
        await SaveSelectedCompanyAsync();
        if (companyEditorMode != CompanyEditorMode.View)
        {
            string reason = statusText.Text;
            CancelCompanyEdit();
            return StudioBridgeProtocol.Refuse(request.Id, "save_failed", reason);
        }
        return StudioBridgeProtocol.Accept(
            request.Id,
            new { organization = selectedCompanyEntry?.Profile.OrganizationId, category, added = target.Count - before },
            statusText.Text);
    }

    /// <summary>
    /// site-map: «Байршлын схем / Орчны тойм» › each map › Засварлах › Хадгалах › Болсон -- the editor's own calls.
    /// </summary>
    private async Task<StudioBridgeResponse> BridgeSiteMapAsync(StudioBridgeRequest request)
    {
        if (!state.HasOpenProject)
            return StudioBridgeProtocol.Refuse(request.Id, "no_project", "Нээлттэй төсөл алга. Эхлээд «open-project».");
        if (!EnsureSiteContextEditPermission())
            return StudioBridgeProtocol.Refuse(request.Id, "not_editable", statusText.Text);
        EditSiteContextMaps();
        DateTime until = DateTime.UtcNow.AddSeconds(30);
        while (inlineSiteContextEditor is null && DateTime.UtcNow < until)
            await Task.Delay(200);
        SiteContextMapEditorControl? editor = inlineSiteContextEditor;
        if (editor is null)
            return StudioBridgeProtocol.Refuse(request.Id, "no_editor", statusText.Text);
        try
        {
            string note = await editor.SaveAllPanesForBridgeAsync(TimeSpan.FromSeconds(90));
            return StudioBridgeProtocol.Accept(request.Id, new { saved = true }, note);
        }
        catch (Exception exception) when (exception is TimeoutException or InvalidOperationException)
        {
            return StudioBridgeProtocol.Refuse(request.Id, "save_failed", exception.Message);
        }
    }
}
