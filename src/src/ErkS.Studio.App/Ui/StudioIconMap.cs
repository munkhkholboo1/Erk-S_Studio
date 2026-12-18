namespace ErkS.Studio;

/// <summary>
/// Which Erk-S icon stands for a Segoe MDL2 glyph that a button was built with.
///
/// Studio's buttons were drawn with three kinds of icon at once: filled SVGs,
/// stroked SVGs and Windows font glyphs. The Erk-S icon set (24 px grid,
/// 1.75 px stroke, one accent part) replaces all three, so a glyph button asks
/// here first and keeps the glyph only when no icon is named for it.
/// </summary>
internal static class StudioIconMap
{
    private static readonly IReadOnlyDictionary<string, string> GlyphAssets = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["\uE710"] = "icon-add.svg",
        ["\uE70F"] = "icon-edit.svg",
        ["\uE74E"] = "icon-save.svg",
        ["\uE711"] = "icon-close.svg",
        ["\uE74D"] = "icon-delete.svg",
        ["\uE74A"] = "icon-move-up.svg",
        ["\uE74B"] = "icon-move-down.svg",
        ["\uE73E"] = "icon-confirm.svg",
        ["\uE8E5"] = "icon-add-file.svg",
        ["\uE71B"] = "icon-relink.svg",
        ["\uE72A"] = "icon-include-page.svg",
        ["\uEB9F"] = "icon-visualization.svg",
        ["\uE8A9"] = "icon-building-group.svg",
        ["\uE72B"] = "icon-members.svg",
        ["\uE723"] = "icon-attach.svg",
        ["\uE8A5"] = "icon-download.svg",
        ["\uE8FD"] = "icon-list-view.svg",
        ["\uE80A"] = "icon-thumb-view.svg",
        ["\uE895"] = "icon-refresh.svg",
        ["\uE721"] = "icon-search.svg",
        ["\uE70D"] = "icon-expand.svg",
        // \uE753 (Cloud Sync) stays a font glyph: its colour carries the sync state (ShellView.AlbumRefresh).
        ["\uE7F4"] = "icon-notifications.svg",
        ["\uE72C"] = "icon-update.svg",
    };

    /// <summary>The asset file for a glyph, or null when the glyph has no Erk-S icon yet.</summary>
    public static string? AssetForGlyph(string? glyph) =>
        glyph is not null && GlyphAssets.TryGetValue(glyph, out var asset) ? asset : null;

    public static IEnumerable<string> AllGlyphAssets => GlyphAssets.Values.Distinct(StringComparer.Ordinal);
}
