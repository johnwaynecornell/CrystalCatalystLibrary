# CrystalCatalystLibrary

[Crystal Object Experience](docs/CrystalObjectExperience.md) — Version 0.1, a living design note on constructive authority, semantic objects and graphical composition.

[CrystalTree](Project/CrystalCatalystLibrary.net/docs/CrystalTree.md) — hierarchical navigation over logical collection realization, with independent expansion and customizable connectors.

[CrystalFilePicker](docs/CrystalFilePicker.md) — constructive filesystem navigation, with a hideable directory tree, independent contents selection and Open / Save policies.

[Contextual actions](Project/CrystalCatalystLibrary.net/docs/CrystalContextualActions.md) — optional on-demand construction and delegated interaction.

[Application modernization audit](docs/CrystalApplicationModernization.md) — contemporary application examples, smoke procedures and findings for the next customization and file-picker milestones.

[Upgrade notice · Infrastructure promotion](NOTICE.20261221.InfrastructurePromotion.md) — coordinated managed rebuild.

[Crystal UI Showcase](Project/CrystalCatalystLibrary.net/CrystalUIShowcase/README.md) — live lock glyph, slider, tabs, contextual actions, hierarchical and filesystem navigation, current-entry observation and [composable parameter editor](Project/CrystalCatalystLibrary.net/docs/CrystalParameterEditors.md) examples.

[Upgrade notice · Native requirements](NOTICE.20261215.NativeRequirements.md) — Rebuild the managed tools before querying updated manifests.

CrystalCatalystLibrary is a cross-platform native and managed windowing/rendering substrate.

It provides a native C++ window layer with a managed .NET-facing API for presenting pixels, setting icons and cursors, handling window lifecycle, and experimenting with OS-agnostic rendering surfaces.

The current direction is:

~~~text
Native platform window
  + exported C ABI
  + managed .NET wrapper
  + PixData interop
  + Skia/SVG rendering
  = CrystalCatalyst surface
~~~

## Current capabilities

CrystalCatalystLibrary currently includes support for:

- Window creation and lifecycle
- Pixel presentation
- Window icons
- Custom cursors
- Standard cursors
- Animated cursor/icon experiments
- Window title management
- Window size and location management
- Drag/drop and clipboard infrastructure
- Managed SkiaSharp rendering support
- SVG-to-PixData rendering through `CrystalSkia.net`

Platform-specific native implementations currently target Windows and Linux/X11.
See [X11 resize normalization](docs/x11-resize.md) for resize timing and callback behavior.

## Architecture

CrystalCatalystLibrary is built around three cooperating layers.

### Native C++ layer

The native layer owns platform-specific windowing behavior.

The public C-facing ABI is exposed through `_EXPORT_` functions such as:

- `CrystalWindow_Create`
- `CrystalWindow_CreateSimple`
- `CrystalWindow_ApplicationRetain`
- `CrystalWindow_ApplicationRelease`
- `CrystalWindow_PresentPix`
- `CrystalWindow_PresentImage`
- `CrystalWindow_CursorPix`
- `CrystalWindow_SetCursor`
- `CrystalWindow_SetStandardCursor`
- `CrystalWindow_IconPix`
- `CrystalWindow_SetIcon`
- `CrystalWindow_SetSize`
- `CrystalWindow_GetSize`
- `CrystalWindow_SetLocation`
- `CrystalWindow_GetLocation`
- `CrystalWindow_SetTitle`
- `CrystalWindow_GetTitle`
- `CrystalWindow_GetDefaultStockIcon`
- `CrystalWindow_uptimeSeconds`
- `CrystalWindow_uptimeReset`

The exported API is the stable seam used by managed code and may also be used by native consumers.

### Managed .NET layer

The managed layer wraps the native exports and presents a .NET-friendly API.

Managed applications can create windows, assign callbacks, present pixel buffers, set window icons, set custom cursors, and work with native-backed window lifecycle functions through the managed `CrystalWindow` surface.

### PixData layer

`PixData` is the pixel handoff structure used between managed and native code.

It is used for:

- Window presentation
- Window icons
- Custom cursors
- Stock icon data
- Skia-rendered output

The common format currently used by the Skia renderer is:

~~~text
bgra:int8
~~~

## Skia and SVG rendering

`CrystalSkia.net` adds SkiaSharp and Svg.Skia support.

`SvgSkiaRenderer` renders SVG content into `PixData` so the same SVG asset can be used as:

- A window image
- A window icon
- A cursor
- An animated cursor frame
- An animated icon frame

Important renderer features include:

- `Matrix` transform support
- Optional fixed `Size`
- Crop mode
- Configurable `Border`
- Hotspot translation through `TranslateHotSpot`

### Cursor border note

Some platforms, especially Windows, may require extra transparent border space around custom cursor pixel data to prevent corruption, clipping, or rendering artifacts.

`SvgSkiaRenderer.Border` provides this breathing room when rendering cropped cursor assets.

## Configure a .NET 10 consumer

Choose the smallest offering that covers your application. Build
JWCEssentials first, then CrystalCatalystLibrary. Source discovery also
works before provider builds.

| Offering | Consumer surface |
| --- | --- |
| `CrystalLayout` | Standalone layout negotiation, strips and flows, with no graphics dependency |
| `CrystalCatalystLibrary.net` | Windowing and pixel data bindings, including JWCEssentials.net |
| `CrystalOpenGL` | Presentation and pixel upload helpers with Silk.NET.OpenGL |
| `CrystalSkia` | Skia rendering, Svg.Skia, layout, ANSI rendering and platform assets |
| `CrystalOpenAL` | Audio buffers and streaming with Silk.NET.OpenAL and OpenAL Soft, independent of windowing |
| `CrystalOptics` | Display information and screen capture through CrystalOptics.net |
| `ClipFlow.Format` | Typed clipboard formats, endpoints, FluentCommandLine and Skia image handling |

```bash
newage_csproj list --source --repo CrystalCatalystLibrary
newage_csproj show CrystalSkia CrystalOpenGL --recursive
newage_csproj apply MyApp.csproj CrystalSkia CrystalOpenGL --dry-run
newage_csproj apply MyApp.csproj CrystalSkia CrystalOpenGL
```

Run `newage_csproj natives CrystalOpenGL CrystalOptics --all-platforms`
to see inherited requirements. After building CrystalTestExplorer, try
`newage_csproj check --app Project/CrystalCatalystLibrary.net/CrystalTestExplorer/bin/Debug/net10.0`.
The Linux Wayland clipboard backend needs executable `crystal-clipboard`
beside `libCrystalCatalystLibrary.so` in the lib lane. It is optional for other
backends. Check its individual result. Skia and OpenAL Soft runtime assets
come through packages. CrystalOpenAL explicitly lists zero NewAge-staged files.
System OpenGL and audio prerequisites still apply.

These offerings configure managed references. Windowing and clipboard use
require the native CrystalCatalystLibrary runtime. Capture needs native
CrystalOptics. The OpenGL helpers expect the caller to supply a GL context
for rendering. For standalone file application, pass a flat catalog with
the included JWCEssentials offerings as well as the Crystal offerings.
See `JWCEssentials/docs/CSProj-Manifests.md` for details.

From the repository root, run `bash Tools/test_manifest_consumers.sh` in
a configured workspace to build a fresh console project per offering and
compare source and staged results. This headless check never captures the
screen, opens an audio device or reads the clipboard.

## Managed example

~~~csharp
using CrystalCatalystLibrary.net;

Application.Init(args);

var wnd = CrystalWindow.Create(400, 300, "CrystalCatalyst Window");

wnd.OnDraw = handle =>
{
    // Render or provide PixData here.
    // wnd.PresentPix(ref pix);
};

wnd.OnClose = w =>
{
    w.ApplicationRelease();
};

wnd.ApplicationRetain();
wnd.Show(true);

Application.Run();
~~~

## SVG icon/cursor example

~~~csharp
using SkiaSharp;
using CrystalSkia.net;
using CrystalCatalystLibrary.net;

var svg = Crystal.SKSvgFromText(SvgSrc.svgCatalystRotor);

var renderer = new SvgSkiaRenderer
{
    Size = new SKSize(128, 128),
    Crop = false
};

var pix = renderer.RenderPix(svg);

wnd.IconPix(ref pix);

pix.Dispose();
~~~

For custom cursors:

~~~csharp
var cursorSvg = Crystal.SKSvgFromText(SvgSrc.svgCatalystCrystal);

var cursorRenderer = new SvgSkiaRenderer
{
    Crop = true,
    Border = 8
};

var cursorPix = cursorRenderer.RenderPix(cursorSvg);

var hotspot = new SKPoint(6, 4);
var translatedHotspot = cursorRenderer.TranslateHotSpot(hotspot);

wnd.CursorPix(
    ref cursorPix,
    (int)translatedHotspot.X,
    (int)translatedHotspot.Y
);
~~~

## Application: Crystal Test Explorer

Inspect and run registered native and managed tests across a NewAge workspace. Crystal Test Explorer provides a filterable inventory, independent test choices and current-test inspection, and live dispatch diagnostics with archived execution reports. Build the managed solution and launch with `CrystalTestExplorer` from an entered NewAge shell.

[User guide](Project/CrystalCatalystLibrary.net/CrystalTestExplorer/README.md) · [Developer guide](Project/CrystalCatalystLibrary.net/docs/CrystalTestExplorer.md)

## Demo: SvgIconAnimation

`SvgIconAnimation` demonstrates the current managed/native rendering path:

~~~text
SVG asset
  -> SvgSkiaRenderer
  -> PixData
  -> PresentPix / IconPix / CursorPix
  -> native window
~~~

The demo displays an SVG rotor in the window, uses SVG-rendered pixel data as the window icon, and applies a custom cursor rendered from SVG.

## Demo: SlideScramble

`SlideScramble` is a wraparound puzzle built around a simple twist: instead of
sliding individual tiles into an empty space, move whole rows and columns around
the board. Optional rulesets add Portable Lens operations, while configurable
board sizes, challenge generation, and session recording make it a flexible
playground for experimenting with reversible moves.

The game also brings several CrystalCatalyst pieces together in a complete
managed application, including window and input handling, CrystalSkia rendering,
and CrystalOpenAL audio. See the [SlideScramble player guide](Project/CrystalCatalystLibrary.net/SlideScramble/SlideScramble.README.md)
for how to play, or browse the [SlideScramble documentation index](Project/CrystalCatalystLibrary.net/SlideScramble/SlideScramble.md.md)
for gameplay guides and technical notes.

## Dependency guidance

Managed projects should reference the appropriate .NET assemblies/packages instead of relying on ad hoc DLL copying when possible.

SkiaSharp and its native assets should be kept on a coherent version family. For larger workspaces, central package management through `Directory.Packages.props` is recommended.

A typical policy is:

~~~text
Use one SkiaSharp version family across CrystalCatalyst-managed projects.
Keep managed SkiaSharp and native SkiaSharp assets aligned.
Avoid major-version upgrades until intentionally tested.
~~~

## Build instructions

CrystalCatalystLibrary is a NewAge family repository and requires the foundational `JWCEssentials` library and the `NewAge` environment.

### Prerequisites

The recommended way to set up the environment is through the `newage_go.sh` bootstrap script found in [`JWCEssentials`](https://github.com/johnwaynecornell/JWCEssentials)`/Bash/`. This script handles cloning, workspace
configuration, and initial builds.

1.  **Define the NewAge environment variable**:
    ```bash
    export NewAge="$HOME/NewAge"
    ```
2.  **Ensure [`JWCEssentials`](https://github.com/johnwaynecornell/JWCEssentials) is present**:
    If starting fresh, use `newage_go.sh` to initialize the workspace and fetch dependencies.

    or
    ```bash
    export NewAge="$HOME/Home.NewAge"
    mkdir -p "$NewAge"
    cd "$NewAge"
    
    git clone https://github.com/johnwaynecornell/JWCEssentials
    JWCEssentials/configure.sh --newage "$(pwd)"
    
    ./in_this_context.sh Debug -- bash #this enters the context type exit to leave
    ``` 
    
### Fetching

Once within a NewAge context, you can fetch CrystalCatalystLibrary using:

```bash
newage_get.sh CrystalCatalystLibrary
newage_get_deps.sh
newage_all_configure.sh
```

### Building

If `JWCEssentials` has not been built yet, perform a coordinated build of the entire workspace:

```bash
newage_all_build_coordinated.sh
```

To build CrystalCatalystLibrary specifically, use the following commands depending on your target:

```bash
# Full coordinated build (native + managed)
newage_build_coordinated.sh CrystalCatalystLibrary

# Native C++ library only
newage_build_native.sh CrystalCatalystLibrary

# Managed .NET wrapper only
newage_build_managed.sh CrystalCatalystLibrary
```

### Crystal collection layout

The [collection layout guide](Project/CrystalCatalystLibrary.net/docs/CrystalCollectionLayout.md)
covers partial offers, logical collection arrangements, and the headless demo mode.

### Crystal application customization

The [customization guide](Project/CrystalCatalystLibrary.net/docs/CrystalCustomization.md)
covers public styles, cursor providers, custom drawing, and ownership.

### Crystal splitter demo

[CrystalList](Project/CrystalCatalystLibrary.net/docs/CrystalList.md) uses logical collection allocations to acquire graphical presentations on demand. Try the [Crystal List Lab](Project/CrystalCatalystLibrary.net/CrystalListDemo/README.md).

The [Crystal Splitter Lab](Project/CrystalCatalystLibrary.net/CrystalSplitterDemo/README.md)
exercises proportional layout, constrained negotiation, adaptive and nested
panes, and persisted divider preferences.

### Run tests

From this repository’s root in a configured NewAge shell, build the configuration you want to test first. The test commands require Python 3.9 or later.

```bash
newage_build_coordinated.sh CrystalCatalystLibrary Debug
./test-native Debug
./test-managed Debug
```

Add `--list` to either test command to see the registered suites. Managed tests use the binaries for the selected configuration. Add `--build` to build before running.

Desktop and clipboard integration suites require an isolated desktop and explicit opt-in. The testing guide explains how to enable them.

For workspace-wide dispatch, JSON reports, and test registration, see the [NewAge testing guide](https://github.com/johnwaynecornell/JWCEssentials/blob/main/docs/NewAge-Testing.md). Existing workspaces can follow the [upgrade notice](NOTICE.20261209.TestInfrastructure.md) to refresh installed tools.

### Platform notes

#### Linux/X11
Native builds require X11, Xcursor, and OpenGL development headers. Common packages include `libx11-dev`, `libxcursor-dev`, and `libgl1-mesa-dev`.

#### Windows
Native builds require a C++17 compiler (such as MSVC from Visual Studio 2022) and CMake. Windows OS-level double buffering is supported through GDI.

## License

MIT License. See `LICENSE`.
