# Changelog

## 1.0.0

First public release of Atlas Capture Studio, Batch 2 of the NetSec Atlas Top 100.

- Screenshot: full screen, active window, region overlay, 3/5/10 second delay, PNG/JPG/WebP, clipboard copy.
- Screen recorder: full screen, region, and window, with optional system audio and microphone. Presets Tutorial 1080p 30fps (OpenH264), Smooth 60fps (OpenH264), and Compact WebM (VP9 + Opus).
- GIF recorder and video-to-GIF via ImageSharp 2.1.11, with FPS, width, and loop controls. Video frames are extracted by the LGPL FFmpeg build.
- Clipboard history stored only on this PC, with search, pin, copy, paste, clear, and pause.
- Sound recorder with a live level meter, WAV direct, and MP3 (LAME) or M4A (AAC) through FFmpeg.
- OCR through Windows.Media.Ocr for English and Arabic, with a Tesseract command path when `tesseract.exe` is already installed.
- Color picker with a magnified sample and HEX, RGB, HSL, HSV, and CMYK. RGB and XYZ go through Colourful.
- Scrolling capture with overlap detection and manual or automatic stitching.
- Annotation (SkiaSharp) with undo/redo and PNG/JPG/WebP export.
- Always on top via `SetWindowPos` / `HWND_TOPMOST`, plus Ctrl+Shift+A and restore all.
- Destructive redaction: blur, pixelate, and solid black overwrite pixels. The exported PNG does not keep the original pixels.
- Dark default theme, light mode toggle, sidebar scroll that stays put, drag and drop, progress, cancel, status text, and Open Output Folder.
- One-click LGPL FFmpeg download into LocalAppData. `ffmpeg.exe` is not in the repository.
- xUnit tests and a Windows workflow that builds, tests, publishes `AtlasCaptureStudio.exe`, and checks `--version` and `--self-test`.
