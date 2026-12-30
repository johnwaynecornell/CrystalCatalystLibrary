using System.Text;
using CrystalCatalystLibrary.net;
using CrystalClipboardDemo;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class CrystalClipboardTests
{
    [Fact]
    public void AcquiringBindingsIsInertAndReadsAndRepeatedWritesAreFresh()
    {
        var backend = new Backend();
        var text = Assert.IsType<JWCEssentials.net.Binding.BoundVar<string?>>(backend.Bindings.GetText(" TEXT "));
        Assert.NotNull(backend.Bindings.GetImage());
        Assert.Null(backend.Bindings.GetText("image"));
        Assert.Null(backend.Bindings.GetText("unknown"));
        Assert.Equal(0, backend.Reads);
        Assert.Equal(0, backend.Writes);

        Assert.Null(text.Value);
        text.Value = "";
        Assert.Equal("", text.Value);
        text.Value = "Café 漢字 🙂";
        text.Value = "Café 漢字 🙂";
        Assert.Equal("Café 漢字 🙂", text.Value);
        backend.Payloads.Clear(); // An external app now owns an incompatible clipboard.
        Assert.Null(text.Value);
        Assert.Equal(4, backend.Reads);
        Assert.Equal(3, backend.Writes);
        Assert.Throws<ArgumentNullException>(() => text.Value = null);
        Assert.Single(backend.Errors);
        Assert.Equal(3, backend.Writes);
    }

    [Theory]
    [InlineData("html", "text/html", "<b>日本語</b>")]
    [InlineData("rtf", "text/rtf", "{\\rtf1\\ansi café}")]
    [InlineData("svg", "image/svg+xml", "<svg xmlns='http://www.w3.org/2000/svg'/>")]
    public void MarkupRoundTripsWithoutCreatingPlainText(string type, string format, string content)
    {
        var backend = new Backend();
        var binding = backend.Bindings.GetText(type)!;
        binding.Value = content;
        Assert.Contains(format, backend.Payloads.Keys);
        Assert.Equal(content, binding.Value);
        Assert.Null(backend.Bindings.GetText("text")!.Value);
        Assert.Empty(backend.Errors);
    }

    [Theory]
    [InlineData("application/vnd.example.specimen+json")]
    [InlineData("application/vnd.example.second+json")]
    public void JsonOffersTypedGenericAndPlainTextAndPrefersTyped(string type)
    {
        var backend = new Backend();
        const string json = "{\"name\": \"雪 🙂\"}\n";
        var format = new CrystalClipboardTextFormat(type, ["application/json", "text/plain"], ["application/json", "text/plain"]);
        var binding = backend.Bindings.GetText(format);
        binding.Value = json;
        Assert.Equal(3, backend.Payloads.Count);
        Assert.Equal(json, backend.Bindings.GetText("text")!.Value);
        Assert.Equal(json, backend.Bindings.GetText("application/json")!.Value);
        backend.Payloads["text/plain"] = Encoding.UTF8.GetBytes("plain");
        backend.Payloads["application/json"] = Encoding.UTF8.GetBytes("generic");
        Assert.Equal(json, binding.Value);
        backend.Payloads.Remove(type);
        Assert.Equal("generic", binding.Value);
        backend.Payloads.Remove("application/json");
        Assert.Equal("plain", binding.Value);
    }

    [Fact]
    public void DescriptorOwnsFallbackAndOfferPolicy()
    {
        var backend = new Backend();
        string[] aliases = ["text/plain"];
        var descriptor = new CrystalClipboardTextFormat("application/example", aliases, []);
        aliases[0] = "application/json";
        var binding = backend.Bindings.GetText(descriptor);
        binding.Value = "";
        Assert.Single(backend.Payloads);
        Assert.Equal("", binding.Value);
        backend.Payloads.Clear();
        backend.Payloads["UTF8_STRING"] = Encoding.UTF8.GetBytes("雪");
        Assert.Equal("雪", binding.Value);
        Assert.Throws<ArgumentException>(() => new CrystalClipboardTextFormat("INVALID"));
    }

    [Fact]
    public void LegacyFormatsAndFileListsHaveExplicitConversion()
    {
        var backend = new Backend();
        backend.Payloads["STRING"] = [0xe9];
        Assert.Equal("é", backend.Bindings.GetText("text")!.Value);
        backend.Payloads["HTML"] = [0xff, 0xfe, .. Encoding.Unicode.GetBytes("<b>Ω</b>")];
        Assert.Equal("<b>Ω</b>", backend.Bindings.GetText("html")!.Value);

        var files = backend.Bindings.GetText("files")!;
        string path = Path.GetFullPath("sample.txt");
        files.Value = path + "\r\n" + path + "\r\n";
        Assert.Equal(path + "\n" + path, files.Value);
        Assert.Throws<ArgumentException>(() => files.Value = "relative/file");
    }

    [Fact]
    public void FailedReadsAndWritesReportErrorsWithoutReturningOldValues()
    {
        var backend = new Backend();
        var text = backend.Bindings.GetText("text")!;
        text.Value = "initial";
        Assert.Equal("initial", text.Value);
        backend.Payloads["text/plain"] = [0xff];
        Assert.Throws<DecoderFallbackException>(() => text.Value);
        backend.Payloads.Clear();
        Assert.Null(text.Value);

        var bindings = new CrystalClipboardBindings(_ => null,
            _ => throw new InvalidOperationException("Clipboard busy"), backend.Errors.Add);
        Assert.Throws<InvalidOperationException>(() => bindings.GetText("html")!.Value = "<b>text</b>");
        Assert.Equal(2, backend.Errors.Count);
    }

    [Fact]
    public void ImagesBorrowWritesAndReturnIndependentOwnedReads()
    {
        var backend = new Backend();
        var binding = backend.Bindings.GetImage();
        using var bitmap = new SKBitmap(3, 2);
        bitmap.Erase(new SKColor(28, 230, 50));
        using (var image = SKImage.FromBitmap(bitmap))
        {
            binding.Value = image;
            Assert.Equal(3, image.Width);
            binding.Value = image;
        }
        Assert.Equal(2, backend.Writes);

        using var first = binding.Value;
        using var second = binding.Value;
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotSame(first, second);
        first.Dispose();
        using var pixels = SKBitmap.FromImage(second);
        Assert.Equal((3, 2), (pixels.Width, pixels.Height));
        Assert.Equal(new SKColor(28, 230, 50), pixels.GetPixel(2, 1));
        backend.Payloads.Clear();
        Assert.Null(binding.Value);
        Assert.Throws<ArgumentNullException>(() => binding.Value = null);
        backend.Payloads["image/png"] = [1, 2, 3];
        Assert.Throws<InvalidOperationException>(() => binding.Value);
    }

    [Fact]
    public void DemoCommandsUseSelectedTypeAndKeepImageDataAcrossResizes()
    {
        var backend = new Backend();
        using var panel = new ClipboardDemoPanel(new CrystalPanelServices
        {
            GetClipboard = backend.Bindings.GetText,
            GetClipboardText = backend.Bindings.GetText,
            GetImageClipboard = backend.Bindings.GetImage
        });
        Assert.Equal(0, backend.Reads);
        Assert.Equal(0, backend.Writes);

        ClickButton(1); // HTML
        ClickButton(8); // Write
        Assert.Contains("text/html", backend.Payloads.Keys);
        ClickButton(7); // Read
        Assert.Equal(1, backend.Reads);

        ClickButton(5); // Image
        ClickButton(8);
        Assert.Contains("image/png", backend.Payloads.Keys);
        ClickButton(7);
        Assert.Equal(2, backend.Reads);
        ClickButton(9, width: 510); // Copy Result Image after the toolbar wraps
        Assert.Contains("image/png", backend.Payloads.Keys);
        Assert.Equal(3, backend.Writes);

        void ClickButton(int index, float width = 900)
        {
            const float height = 500;
            var host = panel.Host.Layout.Suggest((width, height)).First();
            new LayoutPlacement(host, (0, 0)).Arrange();
            var content = host.Children[0];
            var toolbar = content.Proposition.Children[0];
            var commands = toolbar.Proposition.Children[0];
            var button = commands.Proposition.Children[index];
            var point = new System.Drawing.PointF(
                content.Offset.X + toolbar.Offset.X + commands.Offset.X + button.Offset.X + button.Proposition.Size.Width / 2,
                content.Offset.Y + toolbar.Offset.Y + commands.Offset.Y + button.Offset.Y + button.Proposition.Size.Height / 2);
            panel.Host.PointerDown(point, CrystalMouseButton.Left);
            panel.Host.PointerUp(point, CrystalMouseButton.Left);
        }
    }

    private sealed class Backend
    {
        internal Backend() => Bindings = new(formats =>
        {
            Reads++;
            string? match = formats.FirstOrDefault(Payloads.ContainsKey);
            return match is null ? null : (match, Payloads[match]);
        }, formats =>
        {
            Writes++;
            Payloads = new Dictionary<string, byte[]>(formats);
        }, Errors.Add);

        internal CrystalClipboardBindings Bindings { get; }
        internal int Reads { get; private set; }
        internal int Writes { get; private set; }
        internal Dictionary<string, byte[]> Payloads { get; private set; } = new();
        internal List<string> Errors { get; } = [];
    }
}
