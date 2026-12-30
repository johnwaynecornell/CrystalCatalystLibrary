using System.Text;
using JWCEssentials.net.Binding;
using SkiaSharp;

namespace CrystalSkia.net;

internal sealed class CrystalClipboardBindings(
    Func<IReadOnlyList<string>, (string Format, byte[] Bytes)?> read,
    Action<IReadOnlyDictionary<string, byte[]>> write,
    Action<string> reportError)
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly Encoding RtfBytes = Encoding.GetEncoding(28591,
        EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    private static readonly string[] PlainFormats = ["text/plain", "text/plain;charset=utf-8", "UTF8_STRING", "STRING", "TEXT"];
    private static readonly string[] RasterFormats = ["image/png", "image/bmp", "image/jpeg", "image/webp", "image/gif"];

    internal BoundVar<string?>? GetText(string type)
    {
        string? requested = type?.Trim().ToLowerInvariant();
        bool json = requested == "application/json" || requested?.EndsWith("+json", StringComparison.Ordinal) == true;
        string[]? formats = requested switch
        {
            "text" => PlainFormats,
            "application/json" => ["application/json", .. PlainFormats],
            _ when json && CrystalClipboardTextFormat.IsPortableName(requested) =>
                [requested!, "application/json", .. PlainFormats],
            "html" => ["text/html", "HTML", "HTML_TEXT"],
            "rtf" => ["text/rtf", "application/rtf", "text/richtext", "Rich Text Format"],
            "svg" => ["image/svg+xml", "image/svg"],
            "files" => ["text/file-uri"],
            _ when CrystalClipboardTextFormat.IsPortableName(requested) => [requested!],
            _ => null
        };
        return formats is null ? null : BindText(formats, json ? ["application/json", "text/plain"] :
            formats[0] == "text/rtf" && OperatingSystem.IsLinux() ? ["application/rtf"] : []);
    }

    internal BoundVar<string?> GetText(CrystalClipboardTextFormat descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        var formats = new[] { descriptor.Name }.Concat(descriptor.ReadFallbacks)
            .SelectMany(name => name == "text/plain" ? PlainFormats : [name])
            .Distinct(StringComparer.Ordinal).ToArray();
        return BindText(formats, descriptor.OfferAliases);
    }

    private BoundVar<string?> BindText(string[] formats, IReadOnlyList<string> aliases) => new(
            () => Report(() => read(formats) is { } payload ? DecodeText(formats[0], payload) : null),
            value => Report(() =>
            {
                if (value is null) throw new ArgumentNullException(nameof(value), "Use an empty string to copy empty text.");
                if (value.Contains('\0')) throw new ArgumentException("Clipboard text cannot contain a NUL character.", nameof(value));
                string format = formats[0];
                if (format == "text/file-uri") value = NormalizeFiles(value);
                var encoding = format == "text/rtf" ? RtfBytes : Utf8;
                var bytes = encoding.GetBytes(value);
                var representations = new Dictionary<string, byte[]> { [format] = bytes };
                foreach (var alias in aliases) representations[alias] = bytes;
                write(representations);
                return true;
            }));

    internal CrystalImageClipboardBinding GetImage() => new(
        () => Report(() =>
        {
            if (read(RasterFormats) is not { } payload) return null;
            using var data = SKData.CreateCopy(payload.Bytes);
            using var codec = SKCodec.Create(data);
            using var bitmap = codec is null ? null : SKBitmap.Decode(codec);
            if (bitmap is null)
                throw new InvalidOperationException($"The clipboard contains an invalid {payload.Format} image.");
            return SKImage.FromBitmap(bitmap)
                ?? throw new InvalidOperationException("The clipboard image could not be realized.");
        }),
        image => Report(() =>
        {
            ArgumentNullException.ThrowIfNull(image);
            ObjectDisposedException.ThrowIf(image.Handle == IntPtr.Zero, image);
            using var encoded = image.Encode(SKEncodedImageFormat.Png, 100)
                ?? throw new InvalidOperationException("The clipboard image could not be encoded as PNG.");
            write(new Dictionary<string, byte[]> { ["image/png"] = encoded.ToArray() });
            return true;
        }));

    private static string NormalizeFiles(string value)
    {
        var paths = value.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(path => path.TrimEnd('\r')).ToArray();
        if (paths.Length == 0 || paths.Any(path => path.Contains('\r') || !Path.IsPathFullyQualified(path)))
            throw new ArgumentException("File clipboard content requires one absolute local path per line.", nameof(value));
        return string.Join('\n', paths);
    }

    private static string DecodeText(string type, (string Format, byte[] Bytes) payload)
    {
        ReadOnlySpan<byte> bytes = payload.Bytes;
        if (type == "text/rtf" || payload.Format == "STRING") return Encoding.Latin1.GetString(bytes).TrimEnd('\0');
        if (bytes.StartsWith(new byte[] { 0xff, 0xfe }))
            return new UnicodeEncoding(false, true, true).GetString(bytes[2..]).TrimEnd('\0');
        if (bytes.StartsWith(new byte[] { 0xfe, 0xff }))
            return new UnicodeEncoding(true, true, true).GetString(bytes[2..]).TrimEnd('\0');
        if (bytes.StartsWith(new byte[] { 0xef, 0xbb, 0xbf })) bytes = bytes[3..];
        return Utf8.GetString(bytes).TrimEnd('\0');
    }

    private T Report<T>(Func<T> access)
    {
        try { return access(); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException)
        {
            reportError(error.Message);
            throw;
        }
    }
}
