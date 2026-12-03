using ErkS.Platform.Core;

namespace ErkS.Studio;

/// <summary>
/// The location sub-covers of a multi-location urban album (sectionKey "category:Бэлх")
/// take their relative order from this device's print order.
/// </summary>
/// <remarks>
/// 🔴 ART-07, 2026-12-04: an existing component keeps the order the shared album holds, so the
/// sub-covers stayed Бэлх 300, Донгой 400, Чулуут 500 while the album prints Донгой, Бэлх,
/// Чулуут - and the server ranks each location block by its sub-cover's order. The sub-covers
/// swap the orders they already hold among themselves, so no other component moves.
/// </remarks>
internal static class StudioUrbanLocationSubCoverOrderPolicy
{
    private const string LocationSectionPrefix = "category:";

    public static void Apply(IReadOnlyList<StudioCloudAlbumSection> components)
    {
        ArgumentNullException.ThrowIfNull(components);

        StudioCloudAlbumSection[] subCovers = components
            .Where(IsLocationSubCover)
            .OrderBy(component => (component.PageNumbers ?? []).DefaultIfEmpty(int.MaxValue).Min())
            .ToArray();
        if (subCovers.Length < 2)
            return;

        int[] orders = subCovers.Select(component => component.Order).Order().ToArray();
        for (int index = 0; index < subCovers.Length; index++)
            subCovers[index].Order = orders[index];
    }

    private static bool IsLocationSubCover(StudioCloudAlbumSection component) =>
        ProjectCloudSyncMetadata.IsBuildingSubCoverComponentCode(component.Code ?? "") &&
        (component.SectionKey ?? "").Trim().StartsWith(
            LocationSectionPrefix,
            StringComparison.OrdinalIgnoreCase);
}
