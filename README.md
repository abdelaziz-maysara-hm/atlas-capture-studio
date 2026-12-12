# Atlas Capture Studio

Free, lightweight Windows capture studio for [netsecatlas.com](https://netsecatlas.com). Batch 2 of the NetSec Atlas Top 100 Free Windows Programs (catalog items 11–22): screenshots, screen and GIF recording, clipboard history, sound, OCR, a color picker, scrolling capture, annotation, video-to-GIF, always-on-top, and destructive redaction.

Version 1.0 is a single modern WPF app. Dark is the default. Light mode is one click. It does not phone home, require an account, or bundle FFmpeg.

## Tools

| # | Tool | What it does |
| --- | --- | --- |
| 11 | Screenshot | Full screen, active window, or a dragged region. Delay of 3, 5, or 10 seconds. PNG, JPG, or WebP, plus copy to the clipboard. |
| 12 | Screen Recorder | Full screen, region, or window. Optional system audio and microphone. Presets: Tutorial 1080p 30fps, Smooth 60fps, Compact WebM. |
| 13 | GIF Recorder | Records a region directly to an animated GIF. FPS, max width, and loop count. |
| 14 | Clipboard History | Local searchable history of text and images. Pin, copy, paste, clear, and pause. No cloud. |
| 15 | Sound Recorder | Microphone and/or Windows loopback, live level meter, WAV or MP3/M4A. |
| 16 | OCR | Text from an image file or a screen region. Windows OCR when the language is installed, Tesseract when `tesseract.exe` is present. English and Arabic. |
| 17 | Color Picker | Live magnified eyedropper. HEX, RGB, HSL, HSV, CMYK, and a recent palette. |
| 18 | Scrolling Capture | Manual snaps, dropped images, or an automatic scroll-and-stitch. Overlap is detected, not guessed. |
| 19 | Annotate | Arrows, rectangles, ellipses, pen, callouts, numbered steps, crop, undo/redo. Export PNG, JPG, or WebP. |
| 20 | Video to GIF | A local clip range becomes an optimized GIF. FPS and width controls. |
| 21 | Always on Top | Lists open windows, pins them with `HWND_TOPMOST`, hotkey **Ctrl+Shift+A**, and restore all. |
| 22 | Redact | Blur, pixelate, or solid black. The exported file has those pixels overwritten. Undo lasts only for the editing session. |

Every tool shows progress, a status line, Cancel, and **Open Output Folder**. The sidebar does not jump when you pick a tool.

Drag and drop is on OCR, scrolling capture, annotate, redact, and video to GIF.

## Output folders

Pictures go to `Pictures\AtlasCaptureStudio\<tool>`. Video and audio go to `Videos\AtlasCaptureStudio\<tool>`. Clipboard history and settings stay in `%LocalAppData%\AtlasCaptureStudio`.

## FFmpeg

Screen recording, MP3/M4A encoding, and video-to-GIF need FFmpeg. The app does not ship `ffmpeg.exe`.

**Download FFmpeg (LGPL)** fetches the [BtbN](https://github.com/BtbN/FFmpeg-Builds) win64 LGPL build into `%LocalAppData%\AtlasCaptureStudio\ffmpeg\`. That build includes OpenH264, VP9, Opus, and LAME. It does not include GPL encoders such as x264 or x265. The command builders refuse those codecs.

If FFmpeg is already on `PATH`, the app uses that instead.

H.264 presets use `libopenh264`. Some LGPL builds still expect Cisco's OpenH264 DLL at runtime. If a 1080p recording fails, use **Compact WebM** (VP9), which does not need that DLL.

## OCR languages

Windows.Media.Ocr is used first, for English (`en`) and Arabic (`ar`) when those Windows language packs include OCR. If Windows returns no text, the app looks for `tesseract.exe` on `PATH` or in `%LocalAppData%\AtlasCaptureStudio\tesseract\`. Tessdata in a `tessdata` folder next to that executable is passed with `--tessdata-dir`. Tesseract is Apache-2.0 and is not bundled.

## Build

Requires the .NET 10 SDK.

```bash
dotnet test AtlasCaptureStudio.slnx
dotnet run --project src/AtlasCaptureStudio.App
```

Headless checks, including on the published exe:

```bash
AtlasCaptureStudio.exe --version
AtlasCaptureStudio.exe --self-test
```

Both exit 0 on success. `--self-test` exits 1 if a check fails. The published app is a Windows GUI binary, so double-clicking it does not open a console. The Windows CI workflow starts `--version` and `--self-test` with `Start-Process -Wait -PassThru` and checks the exit code.

Publish the single-file app:

```bash
dotnet publish src/AtlasCaptureStudio.App/AtlasCaptureStudio.App.csproj ^
  -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

`AtlasCaptureStudio.Core` and the tests target `net10.0`. The WPF app targets `net10.0-windows10.0.19041.0` so it can call Windows OCR. That is the Windows 10 form of `net10.0-windows`.

## Project layout

- `src/AtlasCaptureStudio.Core` — image encode, GIF, stitching, annotation, redaction, color, clipboard store, FFmpeg command builders, self-test. No UI.
- `src/AtlasCaptureStudio.App` — WPF shell, Win32 capture, NAudio recording, Windows OCR.
- `tests/AtlasCaptureStudio.Tests` — xUnit coverage for the core, including a check that redaction destroys the original pixels.

## License

The app's own code is [MIT](LICENSE). Third-party terms are in [THIRD-PARTY-LICENSES.md](THIRD-PARTY-LICENSES.md).

ImageSharp is pinned to **2.1.11** (Apache-2.0). Version 3.x uses the Six Labors Split License and is not used. Drawing is SkiaSharp (MIT), not ImageSharp.Drawing.
