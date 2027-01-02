# UILayout

UILayout is a simple, performant, layout-based, cross-platform user interface library for .NET languages. It began as the UI framework for [my games](https://www.facebook.com/nostaticsoftware/) back in the day - starting on XBOX Indie Games, and moving on from there to XBOX, Nintendo, PlayStation and Steam and mobile platforms. It has become the UI framework for most of my cross-platform app development. 

# Platforms Supported

UILayout draws with OpenGL (GPU) or SkiaSharp (CPU), on .NET 10. Apps open a window with `LayoutWindow`, or run inside
another application's window (an audio plugin editor, for example). On Android, they draw in a
`LayoutView`.

Tested platforms:
- Windows x64
- Linux x64 (X11)
- macOS arm64 (Apple Silicon)
- Android (OpenGL ES or SkiaSharp)

# Architecture

- **Cross-platform:** one code base on Windows, Linux, macOS and Android, with OpenGL or SkiaSharp
  underneath.
- **High performance:** a retained element tree, laid out when it changes, drawn in batches.
- **Hardware acceleration:** GPU rendering with the OpenGL backend.
- **Low GC pressure:** steady-state frames don't allocate, so the garbage collector stays quiet (important for audio and
  game apps).
- **High DPI support:** layout in logical units, scaled to the display; images carry a density, so high-resolution
  images draw pixel for pixel at a matching scale.
- **Themeable:** every control takes its colors, fonts and images from one theme (`Layout.Theme`). Images are white
  with alpha, so they can be tinted or swapped.
- **Embeddable:** can run inside another application's window (for example, an audio plugin editor in a DAW), or as an
  app of its own.
- **Touch and mouse:** input is handled as touches, with mouse and keyboard support on top.

# Functionality

<img width="744" height="562" alt="UILayout" src="https://github.com/user-attachments/assets/f2df69ae-8bce-4151-b11b-8d0256ff23cb" />

UILayout provides the following:

- Layout structure (dock, horizontal/vertical stacks, etc.)
- UI controls (buttons, text blocks, text boxes, sliders, menus, dialogs, scrollbars, tab panels, swipe lists, etc.)
- Split panels with a divider to drag, side by side or one above the other
- Popups and dialogs, tooltips
- Input-style controls (framed buttons, drop-downs, check lists, sections) following the theme
- Image rendering (images, ninepatch images, rotation, tinting, batching, image atlases, image densities)
- Anti-aliased lines, curves and text of any size, and an element to zoom and pan them in
- Clipping to element bounds
- Font rendering (skia text rendering, bitmap fonts)
- Mouse/Keyboard/Touch input handling, hover, drag and drop
- Open and save file dialogs

# Packages

UILayout is on NuGet. Reference one backend:

- **UILayout.OpenGL:** UILayout drawn with OpenGL 3.3 (GPU), in a `LayoutWindow` or inside another application's window.
  New in 0.2.0: it replaces UILayout.MonoGame.
- **UILayout.Skia:** UILayout drawn with SkiaSharp (CPU), in a `LayoutWindow`.

They bring in **UILayout.Windowing** (native windows on Windows, X11 and macOS). An app with images of its own also references
**UILayout.ImageSheetProcessor** (see "Images" below).

On Android, UILayout.Windowing's `AndroidWindow` is the view the activity shows, and the backend's `LayoutView` draws the layout in
it:

```csharp
AndroidWindow window = new AndroidWindow(this);
view = new LayoutView(window, layout);      // view.Close() in OnDestroy

SetContentView(window.View);
```

The **UILayout.MonoGame** package is gone (0.2.0-preview.1 was the last): move to UILayout.OpenGL, where `MonoGameLayout`
is `GpuLayout` and `MonoGameHost` is `GpuHost`. Its source was last in commit `97a78a0`. An app needs the same backend as
the UILayout libraries it uses.

From source, the projects are the same, plus the test apps.

# Getting Started

A window with a button:

```csharp
using UILayout;

SkiaLayout layout = new SkiaLayout();   // or GpuLayout, with UILayout.OpenGL

using var window = new LayoutWindow("Hello", 400, 300, layout);

VerticalStack stack = new VerticalStack { ChildSpacing = 10 };

TextBlock text = new TextBlock("Hello");
stack.Children.Add(text);
stack.Children.Add(new TextButton("Click me", () => text.Text = "Clicked"));

layout.RootUIElement = stack;

window.Run();
```

Elements are made after the layout is attached to its window. The included test UI shows most of the controls:

https://github.com/mikeoliphant/UILayout/blob/master/UILayout.Test/LayoutTest.cs


# Images

UILayout's own images (frames, buttons, sliders, the fonts) come prebuilt. For images of your own, reference
**UILayout.ImageSheetProcessor** and declare them in the project file. They're rendered with UILayout's into one set of
image sheets at each density when the app builds:

```xml
<PropertyGroup>
  <ImageSheetIncludeReferences>true</ImageSheetIncludeReferences>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="UILayout.ImageSheetProcessor" Version="0.2.0" PrivateAssets="all" />
  <ImageSource Include="Images\*.svg" ForceWhite="true" />
</ItemGroup>
```

Then load them from the app before the window is made, and use them by file name:

```csharp
layout.ImageAssembly = typeof(Program).Assembly;
...
stack.Children.Add(new ImageElement("Star")); // Where "Star" is an image in your image assembly
```

UILayout also has icons for common buttons (file operations, transport controls, settings and so on), named in the
`Icons` class: `new ImageButton(Icons.FileOpen)`, or `Icons.Small(Icons.FileOpen)` for a smaller one.

`ForceWhite` makes an image white so it can be tinted. SVGs, PNGs and fonts (`ImageFont`) are supported; the options
are listed at the top of
[ImageSheets.targets](https://github.com/mikeoliphant/UILayout/blob/master/UILayout.ImageSheetProcessor/ImageSheets.targets).
A library packed with images of its own takes them along, and the apps using it get them in their sheets too.

Images that need code (computed ones, drop shadows) go in an image DLL: a project that references
**UILayout.ImageSheetProcessor**, sets `ImageSetLibrary` to `true`, and has one public `ImageSet` subclass, with its
source images as embedded resources. The app references it like this:

```xml
<ProjectReference Include="..\MyImages\MyImages.csproj" ReferenceOutputAssembly="false" Private="false"
  OutputItemType="ImageSetAssembly" GlobalPropertiesToRemove="RuntimeIdentifier;SelfContained" />
```

In Visual Studio, add the image project to the solution too.

# Projects using UILayout

Projects using UILayout include:

- [AudioPlugSharp](https://github.com/mikeoliphant/AudioPlugSharp): Audio plugin framework (VST3, CLAP) for C# .NET.
- [ChartPlayer](https://github.com/mikeoliphant/ChartPlayer): Visual player for song charts synchronized to music recordings.
- [Stompbox](https://github.com/mikeoliphant/Stompbox): Guitar amplification and effects pedalboard simulation.
- [nam-cpu-trainer](https://github.com/mikeoliphant/nam-cpu-trainer): Very fast local Neural Amp Modeler training on CPU/GPU
- [FaustVst](https://github.com/mikeoliphant/FaustVst): Load/edit Faust dsp effects in a VST.
- [ChartConverter](https://github.com/mikeoliphant/ChartConverter): Converts song files to the OpenSongChart format.
- [MusicLib](https://github.com/mikeoliphant/MusicLib): Android TV app for playing music from an SMB share.
- [Generative](https://github.com/mikeoliphant/Generative): Generative art experiments in C# using SkiaSharp.

