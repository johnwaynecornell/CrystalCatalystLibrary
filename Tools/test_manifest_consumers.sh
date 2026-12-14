#!/usr/bin/env bash
# Run after JWCEssentials and Crystal managed builds in a configured workspace.
# Isolate consumers so one offering cannot hide a missing dependency in another.
set -euo pipefail
scratch="$(mktemp -d)"
trap 'rm -rf -- "$scratch"' EXIT
cd "$scratch"

consumer() (
    local name="$1"
    shift
    dotnet new console -n "$name" -f net10.0 --no-restore </dev/null
    cd "$name"
    cat >Program.cs
    local project="$name.csproj"
    cp "$project" ../original
    newage_csproj apply "$project" "$@" --source --repo CrystalCatalystLibrary
    cp "$project" ../source
    cp ../original "$project"
    newage_csproj apply "$project" "$@"
    cmp ../source "$project"
    dotnet run
)

consumer LayoutGuest CrystalLayout <<'CS'
if (new CrystalLayout.FlowLayout(3, 5).RunSpacing != 5) throw new Exception();
CS

consumer WindowGuest CrystalCatalystLibrary.net <<'CS'
var pixels = new CrystalCatalystLibrary.net.PixData();
JWCEssentials.net.utf8_string_struct format = pixels.pix_format;
Console.WriteLine(format.GetType().Name);
CS

consumer GLGuest CrystalOpenGL <<'CS'
if (!CrystalOpenGL.GLPixFormatMap.TryGetUploadFormat("rgba:int8", out var format, out _, out _))
    throw new Exception();
Console.WriteLine(format);
CS

consumer AudioGuest CrystalOpenAL <<'CS'
var buffer = new CrystalOpenAL.AudioCyclicBuffer(48000);
if (buffer.Capacity < 48000) throw new Exception();
Console.WriteLine(typeof(Silk.NET.OpenAL.AL).FullName);
CS

consumer OpticsGuest CrystalOptics <<'CS'
// Verify the public return type without reading the desktop.
Func<CrystalCatalystLibrary.net.PixData> capture = CrystalOptics.net.ScreenCapture.CaptureDesktop;
Console.WriteLine(capture.Method.Name);
CS

consumer SkiaGuest CrystalSkia <<'CS'
using var svg = CrystalSkia.net.Crystal.SKSvgFromText(
    "<svg xmlns='http://www.w3.org/2000/svg' width='8' height='8'><rect width='8' height='8' fill='red'/></svg>");
using var bitmap = new SkiaSharp.SKBitmap(8, 8);
using var canvas = new SkiaSharp.SKCanvas(bitmap);
canvas.DrawPicture(svg.Picture ?? throw new Exception("SVG load failed"));
if (bitmap.GetPixel(3, 3) != SkiaSharp.SKColors.Red) throw new Exception("SVG render failed");
CS

consumer FormatGuest ClipFlow.Format <<'CS'
using var bitmap = new SkiaSharp.SKBitmap(2, 2);
using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
if (ClipFlow.Format.BmpEncoder.EncodeToBmp(image) is not [66, 77, ..]) throw new Exception("BMP encoding failed");
var grammar = new FluentCommandLine.FluentEnvironment();
ClipFlow.Format.ClipFlow_Fluent.FluentModuleInitialize(grammar);
CS
