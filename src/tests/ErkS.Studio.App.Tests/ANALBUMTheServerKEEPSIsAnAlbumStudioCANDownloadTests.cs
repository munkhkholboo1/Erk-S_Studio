using ErkS.Studio;

namespace ErkS.Studio.App.Tests;

/// <summary>
/// ART-07, 2026-12-03: the server merged revision R5 - 93 pages, 413 MB of EC sheets - and Studio
/// refused to download it at 250 MB, so every Sync after the merge stopped on the revision it had
/// just produced. The server keeps an album up to 512 MB (CloudEraProjectFileStore albumMaxBytes);
/// Studio must be able to take back anything the server agreed to keep.
/// </summary>
public sealed class ANALBUMTheServerKEEPSIsAnAlbumStudioCANDownloadTests
{
    private const long ServerAlbumMaxBytes = 512L * 1024L * 1024L;

    [Fact]
    public void STUDIODownloadsUpToTheSERVERSAlbumCeiling()
    {
        Assert.Equal(ServerAlbumMaxBytes, StudioAccountService.MaxAlbumRevisionPdfBytes);
        Assert.True(413_175_088L <= StudioAccountService.MaxAlbumRevisionPdfBytes);
    }
}
