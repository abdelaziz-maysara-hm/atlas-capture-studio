# Roadmap

Atlas Capture Studio 1.0 ships the twelve Batch 2 tools as one desktop app. Later versions stay free, local, and small.

## 1.1

- Global hotkeys for screenshot, region capture, and GIF record, using the same Win32 path as Ctrl+Shift+A.
- Remember the last region, preset, and output folder per tool.
- A capture history strip so the last few screenshots can be reopened in Annotate or Redact without hunting through the folder.
- Stronger scrolling capture: detect the end of a page when the overlap stops changing, and offer a manual seam nudge when confidence is low.

## 1.2

- Optional Cisco OpenH264 DLL download next to the LGPL FFmpeg build, so Tutorial and Smooth presets do not depend on a DLL the user found elsewhere.
- One-click Tesseract (Apache-2.0) plus English and Arabic tessdata into `%LocalAppData%\AtlasCaptureStudio\tesseract`, used only when Windows OCR has no language pack.
- Annotation text with a chosen font size, and a highlighter that still flattens into pixels on export.

## Later

- Per-monitor recording and a countdown overlay that is not part of the capture.
- GIF optimization pass that drops duplicate frames before ImageSharp encodes.
- Portable mode that keeps settings and FFmpeg beside the exe instead of in LocalAppData.

The license line does not change: own code stays MIT, ImageSharp stays on 2.1.11, and GPL codecs stay out of the command builders.
