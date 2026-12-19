namespace ErkS.Studio.App.Tests;

[Collection("windows")] // real WPF windows, each on its own thread: one at a time
public sealed class AnimatedEmojiTests
{
    [Fact]
    public void CanonicalPickerChoicesResolveToPackagedAssets()
    {
        Assert.Equal(25, StudioEmojiCatalog.Choices.Count);
        Assert.Equal(":erks:", StudioEmojiCatalog.Choices[0]);
        Assert.DoesNotContain("\U0001F525", StudioEmojiCatalog.Choices);

        foreach (string emoji in StudioEmojiCatalog.Choices)
        {
            foreach (double size in new[] { 19d, 34d })
            {
                Assert.True(StudioEmojiCatalog.TryGetAssetPath(emoji, out string path, size));
                Assert.True(File.Exists(path), $"Missing animated emoji asset: {path}");
            }
        }
    }

    [Fact]
    public void ErkSEmojiAreAnimatedInBothDrawings()
    {
        string[] own = StudioEmojiCatalog.Choices.Take(11).ToArray();
        foreach ((double size, int pixels) in new[] { (19d, 32), (34d, 96) })
        {
            foreach (string emoji in own)
            {
                Assert.True(StudioEmojiCatalog.TryGetAssetPath(emoji, out string path, size));
                StudioAnimatedPngSequence sequence = StudioAnimatedPngDecoder.DecodeFile(path)!;
                Assert.True(sequence.Frames.Count > 1, path);
                Assert.All(sequence.Frames, frame => Assert.Equal(pixels, frame.PixelWidth));
            }
        }
    }

    [Fact]
    public void EMOJIArePictured()
    {
        // ERKS_STUDIO_RENDER_DIR: a real window off the screen, only when a person asked for the picture.
        if (Environment.GetEnvironmentVariable("ERKS_STUDIO_RENDER_DIR") is not { Length: > 0 } folder)
            return;
        var thread = new Thread(() =>
        {
            var rows = new System.Windows.Controls.StackPanel { Background = StudioTheme.PanelBrush };
            foreach (double size in new[] { 19d, 25d, 34d })
            {
                var row = new System.Windows.Controls.WrapPanel { Margin = new System.Windows.Thickness(8) };
                foreach (string emoji in StudioEmojiCatalog.Choices)
                {
                    System.Windows.FrameworkElement picture = StudioEmojiPresenter.Create(emoji, size);
                    picture.Margin = new System.Windows.Thickness(4);
                    row.Children.Add(picture);
                }
                rows.Children.Add(row);
            }
            var window = new System.Windows.Window { Left = -9000, Top = -9000, Width = 1120, Height = 260, ShowActivated = false, ShowInTaskbar = false, Content = rows };
            window.Show();
            var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            wait.Tick += (_, _) =>
            {
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)rows.ActualWidth * 2, (int)rows.ActualHeight * 2, 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
                bitmap.Render(rows);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(bitmap) } };
                Directory.CreateDirectory(folder);
                using (FileStream file = File.Create(Path.Combine(folder, "emoji.png")))
                    encoder.Save(file);
                window.Close();
                System.Windows.Threading.Dispatcher.ExitAllFrames();
            };
            wait.Start();
            System.Windows.Threading.Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    [Fact]
    public void ReactionsAreOnlyWhatTheServerAccepts()
    {
        string[] server = ["\U0001F525", ":erks:", "\U0001F44D", "\U0001F914", "new-one"];
        Assert.Equal([":erks:", "\U0001F914", "\U0001F44D", "new-one"], StudioEmojiCatalog.ReactionChoices(server));
    }

    [Fact]
    public void TokenizerPreservesTextAndFindsEmbeddedEmoji()
    {
        IReadOnlyList<StudioEmojiSegment> segments =
            StudioEmojiCatalog.Tokenize("OK \U0001F525 :erks: done");

        Assert.Collection(
            segments,
            item =>
            {
                Assert.False(item.IsEmoji);
                Assert.Equal("OK ", item.Text);
            },
            item =>
            {
                Assert.True(item.IsEmoji);
                Assert.Equal("\U0001F525", item.Text);
            },
            item =>
            {
                Assert.False(item.IsEmoji);
                Assert.Equal(" ", item.Text);
            },
            item =>
            {
                Assert.True(item.IsEmoji);
                Assert.Equal(":erks:", item.Text);
            },
            item =>
            {
                Assert.False(item.IsEmoji);
                Assert.Equal(" done", item.Text);
            });
    }

    [Fact]
    public void FluentFireAssetDecodesAsAnimation()
    {
        Assert.True(
            StudioEmojiCatalog.TryGetAssetPath("\U0001F525", out string path));

        StudioAnimatedPngSequence sequence =
            StudioAnimatedPngDecoder.DecodeFile(path)
            ?? throw new InvalidOperationException("Animated fire asset was not decoded.");

        Assert.True(sequence.Frames.Count > 1);
        Assert.Equal(sequence.Frames.Count, sequence.Delays.Count);
        Assert.All(sequence.Frames, frame =>
        {
            Assert.Equal(96, frame.PixelWidth);
            Assert.Equal(96, frame.PixelHeight);
        });
        Assert.All(sequence.Delays, delay => Assert.True(delay > TimeSpan.Zero));
    }
}
