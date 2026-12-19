using System.IO;
using System.Net;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ErkS.Studio.App.Tests;

/// <summary>The owner's announcement on the home page, against a server of this test's own.</summary>
[Collection("windows")] // real WPF windows, each on its own thread: one at a time
public sealed class StudioPosterTests
{
    [Fact]
    public async Task PUBLISHINGSendsThePictureASmallOneAndTheWords()
    {
        string picture = WritePicture(2400, 3400);
        await using var server = new Server(() => (201, """{"poster":{"id":"p1","title":"V1","imageUrl":"https://x/p1.png","width":2400,"height":3400}}"""));
        try
        {
            byte[]? small = StudioPosterFile.Thumbnail(picture);
            Assert.NotNull(small);
            BitmapFrame frame = BitmapFrame.Create(new MemoryStream(small));
            Assert.Equal(1000, frame.PixelWidth);
            Assert.InRange(frame.PixelHeight, 1416, 1417);

            using StudioAccountService account = SignedIn(server.Url);
            StudioPoster poster = await account.PublishPosterAsync(picture, small, "V1.0 ирлээ", "https://erk-s.mn");
            Assert.Equal("p1", poster.Id);
            (string method, string path, string authorization, string form) = Assert.Single(server.Requests);
            Assert.Equal(("POST", "/api/studio/posters", "Bearer token"), (method, path, authorization));
            foreach (string part in new[] { "name=image", "name=thumbnail", "name=title", "name=linkUrl", "V1.0 ирлээ", "image/png", "image/jpeg" })
                Assert.Contains(part, form, StringComparison.Ordinal);
            Assert.DoesNotContain(Path.GetFileName(picture), form, StringComparison.Ordinal); // the file's own name stays here
        }
        finally
        {
            File.Delete(picture);
        }
    }

    [Fact]
    public async Task THEServersRefusalIsSaidInItsOwnWords()
    {
        await using var server = new Server(() => (403, """{"message":"Зөвхөн Owner постер нийтэлнэ."}"""));
        using StudioAccountService account = SignedIn(server.Url);
        StudioAccountException refused = await Assert.ThrowsAsync<StudioAccountException>(() => account.DeletePosterAsync("p1"));
        Assert.Contains("Зөвхөн Owner постер нийтэлнэ.", refused.Message, StringComparison.Ordinal);
        Assert.Equal(("DELETE", "/api/studio/posters/p1"), (server.Requests.Single().Method, server.Requests.Single().Path));
    }

    [Fact]
    public async Task RIGHTSComeFromTheServerAndAnEmptyAnswerGivesNone()
    {
        await using var yes = new Server(() => (200, """{"canPublish":true,"posters":[{"id":"p1","imageUrl":"https://x/1"}]}"""));
        using StudioAccountService owner = SignedIn(yes.Url);
        Assert.True((await owner.GetPosterRightsAsync()).CanPublish);
        await using var nothing = new Server(() => (200, "{}"));
        using StudioAccountService other = SignedIn(nothing.Url);
        Assert.False((await other.GetPosterRightsAsync()).CanPublish);
    }

    [Fact]
    public void AFILEThatIsNotAPosterIsRefusedBeforeItIsSent()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".gif");
        Assert.NotEqual("", StudioPosterFile.Refusal(path));
        File.WriteAllText(path, "x");
        Assert.Null(StudioPosterFile.Thumbnail(path)); // unreadable: the window refuses it
        try
        {
            Assert.Contains("JPG", StudioPosterFile.Refusal(path), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static StudioAccountService SignedIn(string server)
    {
        var account = new StudioAccountService(new NoCredentials());
        typeof(StudioAccountService).GetProperty(nameof(StudioAccountService.Current))!.SetValue(
            account,
            new StudioAccountSession(server, "owner@example.com", "Owner", "", "", "", "", DateTimeOffset.MaxValue, DateTimeOffset.UtcNow.AddHours(1), "token"));
        return account;
    }

    private static string WritePicture(int width, int height)
    {
        string path = Path.Combine(Path.GetTempPath(), "erks-poster-" + Guid.NewGuid().ToString("N") + ".png");
        BitmapSource picture = BitmapSource.Create(width, height, 300, 300, PixelFormats.Gray8, null, new byte[width * height], width);
        using FileStream file = File.Create(path);
        new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } }.Save(file);
        return path;
    }

    private sealed class NoCredentials : ICredentialStore
    {
        public T? Read<T>(string target) where T : class => null;

        public void Write<T>(string target, string userName, T value)
        {
        }

        public void Delete(string target)
        {
        }
    }

    private sealed class Server : IAsyncDisposable
    {
        private readonly HttpListener listener = new();

        public string Url { get; }
        public List<(string Method, string Path, string Authorization, string Body)> Requests { get; } = [];

        public Server(Func<(int Status, string Json)> answer)
        {
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}";
            probe.Stop();
            listener.Prefixes.Add(Url + "/");
            listener.Start();
            _ = Task.Run(async () =>
            {
                while (listener.IsListening)
                {
                    HttpListenerContext context = await listener.GetContextAsync();
                    using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                    string body = await reader.ReadToEndAsync();
                    Requests.Add((context.Request.HttpMethod, context.Request.RawUrl ?? "", context.Request.Headers["Authorization"] ?? "", body));
                    (int status, string json) = answer();
                    context.Response.StatusCode = status;
                    context.Response.ContentType = "application/json; charset=utf-8";
                    context.Response.Close(Encoding.UTF8.GetBytes(json), false);
                }
            });
        }

        public ValueTask DisposeAsync()
        {
            listener.Stop();
            return ValueTask.CompletedTask;
        }
    }
}
