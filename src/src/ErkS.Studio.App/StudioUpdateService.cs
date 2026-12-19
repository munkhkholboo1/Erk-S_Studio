using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using ErkS.Platform.Core;

namespace ErkS.Studio;

internal sealed class StudioUpdateLatestResponse
{
    public string ProductCode { get; set; } = "";

    public bool IsUpdateAvailable { get; set; }

    public string Version { get; set; } = "";

    public string DownloadUrl { get; set; } = "";

    public string Sha256 { get; set; } = "";

    public string ReleaseNotes { get; set; } = "";

    /// <summary>The Mongolian notes the release was published with («сайт монгол атлаа шинэчлэлийн түүх англиар»).</summary>
    public string ReleaseNotesMn { get; set; } = "";

    /// <summary>What the update dialog shows: the Mongolian notes, the English ones only when there are none.</summary>
    public string DisplayNotes => string.IsNullOrWhiteSpace(ReleaseNotesMn) ? ReleaseNotes : ReleaseNotesMn;

    public bool IsRequired { get; set; }

    public string ServerUrl { get; set; } = "";
}

internal sealed record StudioUpdateProgress(
    int? Percent,
    string Message,
    long DoneBytes = 0,
    long TotalBytes = 0,
    double BytesPerSecond = 0);

internal static class StudioReleaseInfo
{
    public const string ProductCode = "ErkS.Studio";
    public const string DefaultServerUrl = "https://erk-s.mn";
    public const string ProductionUpdatePublisher = "Erk-S LLC";
    public const string DevelopmentUpdatePublisher = "Erk-S CityGen DevMod Local";
    private static readonly IReadOnlyList<string> ProductionPinnedCertificateSha256 =
    [
        "A8A0A7C1435FC0E63A39CB3D101D9A532E1736D83FCBB65246DCA5B485636D8A",
    ];

    public static string DisplayVersion => typeof(StudioReleaseInfo).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(StudioReleaseInfo).Assembly.GetName().Version?.ToString()
        ?? "Unknown";

    /// <summary>
    /// The version as a person reads it, without the commit the build came
    /// from.
    ///
    /// The full string ends in a plus sign and forty hexadecimal characters,
    /// which is what makes a release traceable and what nobody wants to read
    /// in a dialog telling them they are up to date. The hash stays available
    /// on <see cref="DisplayVersion"/> for anything diagnostic.
    /// </summary>
    public static string ShortVersion => DisplayVersion.Split('+')[0];

    public static bool IsDevelopmentBuild => DisplayVersion.Contains("-dev", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The release this source tree was last published as (Studio.Version.props). A development build is that
    /// release plus whatever is not published yet, so it asks for updates as that release: it was offered its
    /// own published self, signed by a publisher a development build does not trust, and the install failed
    /// («студио шинэчлэлт хийж чадахгуй байна», 2026-11-15).
    /// </summary>
    public static string PublishedCounterpartVersion => typeof(StudioReleaseInfo).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(item => item.Key == "StudioPublishedVersion")?.Value?.Trim() ?? "";

    /// <summary>The version the update check reports to the server.</summary>
    public static string UpdateCheckVersion => IsDevelopmentBuild && PublishedCounterpartVersion.Length > 0
        ? PublishedCounterpartVersion
        : ApiVersion;

    public static string ExpectedUpdatePublisher => IsDevelopmentBuild
        ? Environment.GetEnvironmentVariable("ERKS_STUDIO_DEV_UPDATE_PUBLISHER")?.Trim()
            ?? DevelopmentUpdatePublisher
        : ProductionUpdatePublisher;

    public static IReadOnlyList<string> PinnedUntrustedRootCertificateSha256 => IsDevelopmentBuild
        ? Array.Empty<string>()
        : ProductionPinnedCertificateSha256;

    public static string ApiVersion
    {
        get
        {
            string value = DisplayVersion.Trim();
            if (value.StartsWith("Demo ", StringComparison.OrdinalIgnoreCase))
                value = value[5..].Trim();

            int metadataStart = value.IndexOf('+', StringComparison.Ordinal);
            return metadataStart > 0 ? value[..metadataStart].Trim() : value;
        }
    }
}

internal sealed class StudioUpdateService : IUpdatesClient, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly HttpClient httpClient = ErkS.Updates.NetworkFailure.CreateClient(TimeSpan.FromMinutes(30));
    private readonly IAuthenticodeTrustVerifier authenticodeVerifier;

    public StudioUpdateService()
        : this(new WindowsAuthenticodeTrustVerifier())
    {
    }

    internal StudioUpdateService(IAuthenticodeTrustVerifier authenticodeVerifier)
    {
        this.authenticodeVerifier = authenticodeVerifier
            ?? throw new ArgumentNullException(nameof(authenticodeVerifier));
    }

    /// <summary>
    /// Records a refusal, then throws the same exception the caller has always
    /// caught.
    ///
    /// 🔴 EnsureSuccessStatusCode() IS THE WORST OF THE THREE SHAPES THIS
    /// PLATFORM LOSES REFUSALS IN. A funnel keeps the code and the sentence; a
    /// silent empty list at least leaves the screen honest; this one throws a
    /// bare HttpRequestException with the server's code AND the server's
    /// sentence both destroyed, and nothing downstream can tell «your licence
    /// expired» from «the update server is down». It sat on the update path,
    /// where three separate diagnoses were made in one night.
    ///
    /// The behaviour is UNCHANGED - the same exception, the same callers. Only
    /// the refusal now survives the throw.
    /// </summary>
    private static void RecordThenThrow(HttpResponseMessage response, string what)
    {
        if (response.IsSuccessStatusCode)
        {
            StudioBoundaryRefusals.Cleared(
                StudioBoundaryRoute.Symbol(response.RequestMessage?.RequestUri));
            return;
        }

        StudioBoundaryRefusals.Note(
            StudioBoundaryRoute.Symbol(response.RequestMessage?.RequestUri),
            "",
            (int)response.StatusCode,
            $"{what}: {(int)response.StatusCode} {response.ReasonPhrase}");
        response.EnsureSuccessStatusCode();
    }

    public async Task<StudioUpdateLatestResponse> CheckAsync(CancellationToken cancellationToken = default)
    {
        Uri server = ResolveUpdateServer();
        string product = Uri.EscapeDataString(StudioReleaseInfo.ProductCode);
        // A live-only delta moves the installed version without a new exe: the install manifest knows it.
        string version = Uri.EscapeDataString(StudioDeltaUpdate.InstalledVersion ?? StudioReleaseInfo.UpdateCheckVersion);
        Uri endpoint = new(server, $"api/updates/latest?productCode={product}&currentVersion={version}");
        using HttpResponseMessage response = await httpClient.GetAsync(endpoint, cancellationToken).ConfigureAwait(true);
        RecordThenThrow(response, "Шинэ хувилбарын мэдээллийг авч чадсангүй");
        await using Stream body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(true);
        StudioUpdateLatestResponse result = await JsonSerializer.DeserializeAsync<StudioUpdateLatestResponse>(
            body,
            JsonOptions,
            cancellationToken).ConfigureAwait(true) ?? new StudioUpdateLatestResponse();
        result.ServerUrl = server.GetLeftPart(UriPartial.Authority);
        ValidateCatalogEntry(result);
        return result;
    }

    public async Task<string> DownloadAsync(
        StudioUpdateLatestResponse update,
        IProgress<StudioUpdateProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (!update.IsUpdateAvailable)
            throw new InvalidOperationException("Суулгах шинэ хувилбар алга.");

        ValidateCatalogEntry(update);
        ValidateSha256(update.Sha256);
        Uri downloadUri = ResolveDownloadUri(update);
        string safeVersion = SanitizeFileName(string.IsNullOrWhiteSpace(update.Version) ? "latest" : update.Version);
        string workDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Erk-S Studio",
            "Updates",
            safeVersion);
        Directory.CreateDirectory(workDirectory);
        string destination = Path.Combine(workDirectory, $"ErkS_Studio_{safeVersion}_Setup.exe");
        string partial = destination + ".download";

        try
        {
            // A download stopped by the person or by the network goes on from where it stopped; the hash and the
            // signature are checked on the whole file, so a piece that does not belong is never installed.
            long have = File.Exists(partial) ? new FileInfo(partial).Length : 0;
            using var request = new HttpRequestMessage(HttpMethod.Get, downloadUri);
            if (have > 0)
                request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(have, null);
            using HttpResponseMessage response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(true);
            if (have > 0 && response.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable)
                throw new InvalidDataException("Өмнө татсан хэсэг таарахгүй байна. Дахин эхнээс нь татна уу.");
            RecordThenThrow(response, "Шинэ хувилбарыг татаж чадсангүй");
            if (response.StatusCode != System.Net.HttpStatusCode.PartialContent)
                have = 0; // the server sent the whole file

            long? total = response.Content.Headers.ContentLength + have;
            var clock = Stopwatch.StartNew();
            progress?.Report(new StudioUpdateProgress(total is > 0 ? 0 : null, "Шинэ хувилбарыг татаж байна..."));
            await using Stream source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(true);
            await using (FileStream target = new(
                partial,
                have > 0 ? FileMode.Append : FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                128 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                byte[] buffer = new byte[128 * 1024];
                long received = have;
                int lastPercent = -1;
                while (true)
                {
                    int read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(true);
                    if (read == 0)
                        break;

                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(true);
                    received += read;
                    int? percent = total is > 0
                        ? (int)Math.Clamp(Math.Floor(received * 100d / total.Value), 0, 100)
                        : null;
                    if (percent.HasValue && percent.Value == lastPercent)
                        continue;

                    lastPercent = percent ?? lastPercent;
                    string size = total is > 0
                        ? $"{ToMegabytes(received):0.0} / {ToMegabytes(total.Value):0.0} MB"
                        : $"{ToMegabytes(received):0.0} MB";
                    progress?.Report(new StudioUpdateProgress(
                        percent,
                        $"Татаж байна: {size}",
                        received,
                        total ?? 0,
                        clock.Elapsed.TotalSeconds > 0.5 ? (received - have) / clock.Elapsed.TotalSeconds : 0));
                }
            }

            progress?.Report(new StudioUpdateProgress(null, "Татсан багцыг шалгаж байна..."));
            await UpdatePackageSecurityPolicy.VerifyInstallerAsync(
                partial,
                update.Sha256,
                StudioReleaseInfo.ExpectedUpdatePublisher,
                authenticodeVerifier,
                StudioReleaseInfo.PinnedUntrustedRootCertificateSha256,
                cancellationToken).ConfigureAwait(true);
            ValidateInstallerIdentity(partial, update.Version);
            File.Move(partial, destination, true);
            progress?.Report(new StudioUpdateProgress(100, "Шинэчлэлт суулгахад бэлэн боллоо."));
            return destination;
        }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException)
        {
            TryDelete(partial); // what came is not the release: the next try starts clean
            throw;
        }
    }

    /// <summary>How much an update would fetch, for the choice the person is shown; 0 when it cannot be said.</summary>
    public async Task<long> MeasureAsync(StudioUpdateLatestResponse update, CancellationToken cancellationToken = default)
    {
        try
        {
            Uri server = string.IsNullOrWhiteSpace(update.ServerUrl)
                ? ResolveUpdateServer()
                : new Uri(update.ServerUrl.Trim().TrimEnd('/') + "/", UriKind.Absolute);
            UpdatePackageSecurityPolicy.ValidateTransport(server, StudioReleaseInfo.IsDevelopmentBuild);
            return await StudioDeltaUpdate.MeasureAsync(httpClient, server, update, cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or JsonException or UriFormatException)
        {
            return 0;
        }
    }

    /// <summary>
    /// The delta path first (only changed files); <see cref="StudioDeltaOutcome.NotAvailable"/>
    /// sends the caller to the full installer as before.
    /// </summary>
    public Task<StudioDeltaResult> TryDeltaAsync(
        StudioUpdateLatestResponse update,
        IProgress<StudioUpdateProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (!update.IsUpdateAvailable)
            return Task.FromResult(StudioDeltaResult.None);
        Uri server = string.IsNullOrWhiteSpace(update.ServerUrl)
            ? ResolveUpdateServer()
            : new Uri(update.ServerUrl.Trim().TrimEnd('/') + "/", UriKind.Absolute);
        UpdatePackageSecurityPolicy.ValidateTransport(server, StudioReleaseInfo.IsDevelopmentBuild);
        return StudioDeltaUpdate.TryAsync(httpClient, server, update, progress, cancellationToken);
    }

    public async Task VerifyAndLaunchInstallerAsync(
        string installerPath,
        StudioUpdateLatestResponse update,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        ValidateCatalogEntry(update);
        await UpdatePackageSecurityPolicy.VerifyInstallerAsync(
            installerPath,
            update.Sha256,
            StudioReleaseInfo.ExpectedUpdatePublisher,
            authenticodeVerifier,
            StudioReleaseInfo.PinnedUntrustedRootCertificateSha256,
            cancellationToken).ConfigureAwait(true);
        ValidateInstallerIdentity(installerPath, update.Version);

        _ = Process.Start(new ProcessStartInfo
        {
            FileName = installerPath,
            WorkingDirectory = Path.GetDirectoryName(installerPath) ?? AppContext.BaseDirectory,
            Arguments = CreateInstallerArguments(Environment.ProcessId),
            UseShellExecute = true,
        }) ?? throw new InvalidOperationException("Шинэчлэлтийн installer эхэлсэнгүй.");
    }

    internal static string CreateInstallerArguments(int studioProcessId)
    {
        if (studioProcessId <= 0)
            throw new ArgumentOutOfRangeException(nameof(studioProcessId));

        return $"/update /waitforpid={studioProcessId}";
    }

    public void Dispose() => httpClient.Dispose();

    private static Uri ResolveUpdateServer()
    {
        string value = Environment.GetEnvironmentVariable("ERKS_STUDIO_UPDATE_SERVER_URL")
            ?? StudioReleaseInfo.DefaultServerUrl;
        if (!Uri.TryCreate(value.Trim().TrimEnd('/') + "/", UriKind.Absolute, out Uri? uri))
        {
            throw new InvalidOperationException("Studio update server нь HTTPS эсвэл local loopback хаяг байх ёстой.");
        }

        UpdatePackageSecurityPolicy.ValidateTransport(uri, StudioReleaseInfo.IsDevelopmentBuild);
        return uri;
    }

    private static Uri ResolveDownloadUri(StudioUpdateLatestResponse update)
    {
        Uri server = string.IsNullOrWhiteSpace(update.ServerUrl)
            ? ResolveUpdateServer()
            : new Uri(update.ServerUrl.Trim().TrimEnd('/') + "/", UriKind.Absolute);
        Uri result = Uri.TryCreate(update.DownloadUrl, UriKind.Absolute, out Uri? absolute)
            ? absolute
            : new Uri(server, (update.DownloadUrl ?? "").TrimStart('/'));
        UpdatePackageSecurityPolicy.ValidateTransport(result, StudioReleaseInfo.IsDevelopmentBuild);
        return result;
    }

    internal static void ValidateCatalogEntry(StudioUpdateLatestResponse update)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (!string.IsNullOrWhiteSpace(update.ProductCode) &&
            !update.ProductCode.Trim().Equals(StudioReleaseInfo.ProductCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Шинэчлэлтийн багц '{update.ProductCode}' бүтээгдэхүүнийх байна. Erk-S Studio update биш тул татахгүй.");
        }

        if (string.IsNullOrWhiteSpace(update.DownloadUrl))
        {
            if (update.IsUpdateAvailable)
                throw new InvalidDataException("Studio update download URL дутуу байна.");
            return;
        }

        string path = Uri.TryCreate(update.DownloadUrl, UriKind.Absolute, out Uri? absolute)
            ? absolute.AbsolutePath
            : update.DownloadUrl.Split('?', '#')[0];
        path = Uri.UnescapeDataString(path).Replace('\\', '/');
        string fileName = Path.GetFileName(path);
        bool isStudioFolder = path.Contains("/ErkS.Studio/", StringComparison.OrdinalIgnoreCase);
        bool isStudioInstaller = fileName.StartsWith("ErkS_Studio_", StringComparison.OrdinalIgnoreCase) &&
            fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        if (!isStudioFolder || !isStudioInstaller)
        {
            throw new InvalidDataException(
                "Server өөр бүтээгдэхүүний багц заасан тул Studio update-ийг татсангүй.");
        }
    }

    internal static void ValidateInstallerIdentity(string installerPath, string expectedVersion)
    {
        FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(installerPath);
        if (!string.Equals(versionInfo.ProductName?.Trim(), "Erk-S Studio", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Downloaded package is not an Erk-S Studio installer.");

        string actual = NormalizeProductVersion(versionInfo.ProductVersion);
        string expected = NormalizeProductVersion(expectedVersion);
        if (!string.IsNullOrWhiteSpace(expected) &&
            !string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Studio installer version mismatch. Expected '{expectedVersion}', received '{versionInfo.ProductVersion}'.");
        }
    }

    private static string NormalizeProductVersion(string? value)
    {
        string result = (value ?? "").Trim();
        int metadataStart = result.IndexOf('+', StringComparison.Ordinal);
        if (metadataStart >= 0)
            result = result[..metadataStart].Trim();
        if (result.StartsWith("Demo ", StringComparison.OrdinalIgnoreCase))
            result = result[5..].Trim();
        return result.TrimStart('v', 'V');
    }

    private static void ValidateSha256(string value)
    {
        string normalized = NormalizeSha256(value);
        if (normalized.Length != 64 || normalized.Any(character => !Uri.IsHexDigit(character)))
            throw new InvalidOperationException("Шинэчлэлтийн SHA-256 баталгаажуулалт дутуу байна.");
    }

    private static string NormalizeSha256(string value) => (value ?? "")
        .Trim()
        .Replace(" ", "", StringComparison.Ordinal)
        .Replace("-", "", StringComparison.Ordinal);

    private static string SanitizeFileName(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        return string.Concat((value ?? "latest").Select(character => invalid.Contains(character) ? '_' : character));
    }

    private static double ToMegabytes(long bytes) => bytes / 1024d / 1024d;

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
        }
    }
}
