# UILayout

UILayout is a simple, performant, layout-based, cross-platform user interface library for .NET languages. It began as the UI framework for [my games](https://www.facebook.com/nostaticsoftware/) back in the day - starting on XBOX Indie Games, and moving on from there to XBOX, Nintendo, PlayStation and Steam and mobile platforms. It has become the UI framework for most of my cross-platform app development. 

# Platforms Supported

UILayout draws with either MonoGame (GPU) or SkiaSharp (CPU), on .NET 10. Apps open a window with `LayoutWindow`, or
run inside another application's window (an audio plugin editor, for example).

Tested platforms:
- Windows x64
- Linux x64 (X11)
- Android (MonoGame)


# Architecture

- **Cross-platform:** one code base on Windows, Linux and Android, with SkiaSharp or MonoGame underneath.
- **High performance:** a retained element tree, laid out when it changes, drawn in batches.
- **Hardware acceleration:** GPU rendering with the MonoGame backend.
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
- Popups and dialogs, tooltips
- Input-style controls (framed buttons, drop-downs, check lists, sections) following the theme
- Image rendering (images, ninepatch images, rotation, tinting, batching, image atlases, image densities)
- Clipping to element bounds
- Font rendering (skia text rendering, bitmap fonts)
- Mouse/Keyboard/Touch input handling, hover, drag and drop
- Open and save file dialogs

# Projects

- **UILayout:** the core (shared project): layout, controls, input, the theme.
- **UILayout.MonoGame:** the MonoGame backend, with `LayoutWindow` and embedding in another window.
- **UILayout.Skia:** the SkiaSharp backend, with `LayoutWindow`.
- **UILayout.Windowing:** native windows on Windows and X11, used by both backends.
- **UILayout.ImageSheetProcessor:** builds an app's images (SVG, PNG, fonts) into image sheets at build time.
- **UILayout.MonoGame.Game:** the MonoGame backend as a MonoGame `Game`, for Android.

# Getting Started

Have a look at the included test UI for examples of how to use it:

https://github.com/mikeoliphant/UILayout/blob/master/UILayout.Test/LayoutTest.cs

# Projects using UILayout

Projects using UILayout include:

- [AudioPlugSharp](https://github.com/mikeoliphant/AudioPlugSharp): Audio plugin framework (VST3, CLAP) for C# .NET
- [ChartPlayer](https://github.com/mikeoliphant/ChartPlayer): Visual player for song charts synchronized to music recordings.
- [Stompbox](https://github.com/mikeoliphant/Stompbox): Guitar amplification and effects pedalboard simulation.
- [FaustVst](https://github.com/mikeoliphant/FaustVst): Load/edit Faust dsp effects in a VST.
- [ChartConverter](https://github.com/mikeoliphant/ChartConverter): Converts song files to the OpenSongChart format.
- [MusicLib](https://github.com/mikeoliphant/MusicLib): Android TV app for playing music from an SMB share.
- [Generative](https://github.com/mikeoliphant/Generative): Generative art experiments in C# using SkiaSharp.

