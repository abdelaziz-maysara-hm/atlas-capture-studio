# Third-party licenses

Atlas Capture Studio's own code is MIT. See [LICENSE](LICENSE). The libraries below are used as packages restored by NuGet. Their binaries are not committed to this repository. FFmpeg and Tesseract are optional downloads and are not linked into the executable.

## SixLabors.ImageSharp 2.1.11

- License: Apache-2.0
- Use: PNG, JPEG, and WebP encoding, animated GIF encoding, and pixel access for scrolling capture.
- Pin: **2.1.11 only.** ImageSharp 3.x is published under the Six Labors Split License. This project does not reference 3.x and does not reference `SixLabors.ImageSharp.Drawing`.
- Note: 2.1.11 is an older Apache-2.0 release and has published security advisories. It is pinned on purpose so the app can stay on Apache-2.0. The app processes images the user opens locally. It does not fetch images from the network. NuGet audit warnings for this pin are suppressed in `Directory.Build.props`.

## SkiaSharp 4.159.0

- License: MIT
- Use: annotation drawing and destructive redaction. Redaction writes new pixel values over the source. It does not keep a reversible layer in the exported file.
- Native assets are pulled for the runtime being built. They are not checked in.

## NAudio 2.2.1

- License: MIT
- Use: microphone capture (`WasapiCapture`) and system loopback (`WasapiLoopbackCapture`), plus mixing to WAV. Windows only.

## Colourful 3.2.0

- License: MIT
- Use: sRGB `RGBColor` values and sRGB ↔ XYZ conversion (D65). HSL, HSV, and CMYK are calculated from those Colourful sRGB channels. Colourful's own spaces are CIE spaces, so HSL/HSV/CMYK are not separate Colourful types.

## Microsoft.Windows.CsWin32 0.3.183

- License: MIT
- Use: source-generated P/Invoke for `SetWindowPos`, screen `BitBlt` / `GetDIBits`, window enumeration, hotkeys, the clipboard listener, and `SendInput`. Generated code is not committed.

## CommunityToolkit.Mvvm 8.4.0

- License: MIT
- Use: observable view models and commands in the WPF app.

## xUnit 2.9.3 and Microsoft.NET.Test.Sdk 17.14.1

- License: xUnit is Apache-2.0. The test SDK is MIT.
- Use: `tests/AtlasCaptureStudio.Tests` only. Not shipped in the app.

## FFmpeg (not bundled)

- The in-app downloader requests the BtbN **win64 LGPL** zip (`ffmpeg-master-latest-win64-lgpl.zip`, with a stable LGPL fallback).
- FFmpeg itself is LGPL-2.1 or later for that build. GPL-only libraries such as x264 and x265 are not part of the requested build and are rejected by `EncoderPolicy`.
- Encoders the app asks for: `libopenh264` (BSD, Cisco patent grant), `libvpx-vp9` (BSD), `libopus` (BSD), `aac` (built-in LGPL encoder), `libmp3lame` (LGPL).
- `ffmpeg.exe` and `ffprobe.exe` are written to `%LocalAppData%\AtlasCaptureStudio\ffmpeg\` after the user clicks Download. They are gitignored.

## Tesseract (not bundled)

- License: Apache-2.0
- Use: optional fallback when Windows.Media.Ocr returns no text. The app runs a `tesseract.exe` the user already has. It does not download or link Tesseract.

## Windows OCR

- `Windows.Media.Ocr` is part of Windows. It is not a NuGet dependency and is not redistributed by this project.
