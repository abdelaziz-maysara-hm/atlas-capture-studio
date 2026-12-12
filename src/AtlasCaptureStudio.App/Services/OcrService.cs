using System.Diagnostics;
using AtlasCaptureStudio.Core.Ocr;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace AtlasCaptureStudio.Services;

public static class OcrService
{
    public static async Task<(string Text, string Engine)> RecognizeAsync(byte[] png, string language, CancellationToken cancellationToken)
    {
        var prepared = OcrImagePrep.Prepare(png);
        var windows = await RecognizeWindowsAsync(prepared, language).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(windows))
        {
            return (OcrText.Normalize(windows), "Windows OCR");
        }

        var tesseract = FindTesseract();
        if (tesseract is null)
        {
            throw new InvalidOperationException("Windows OCR has no text for that language. Install the Windows language pack, or place tesseract.exe in %LocalAppData%\\AtlasCaptureStudio\\tesseract.");
        }

        var text = await RunTesseractAsync(tesseract, prepared, language, cancellationToken).ConfigureAwait(false);
        return (OcrText.Normalize(text), "Tesseract");
    }

    private static async Task<string> RecognizeWindowsAsync(byte[] png, string language)
    {
        var parts = new List<string>();
        foreach (var code in OcrLanguages.ToWindows(language))
        {
            var lang = new Language(code);
            var engine = OcrEngine.IsLanguageSupported(lang)
                ? OcrEngine.TryCreateFromLanguage(lang)
                : null;
            if (engine is null)
            {
                continue;
            }

            var text = await RecognizeEngineAsync(engine, png).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(text))
            {
                parts.Add(text);
            }
        }

        if (parts.Count == 0)
        {
            var fallback = OcrEngine.TryCreateFromUserProfileLanguages();
            if (fallback is not null)
            {
                return await RecognizeEngineAsync(fallback, png).ConfigureAwait(false);
            }
        }

        return parts.Count <= 1 ? parts.FirstOrDefault() ?? "" : OcrText.Merge(parts[0], parts.Count > 1 ? parts[1] : "");
    }

    private static async Task<string> RecognizeEngineAsync(OcrEngine engine, byte[] png)
    {
        using var stream = new InMemoryRandomAccessStream();
        var writer = new DataWriter(stream);
        writer.WriteBytes(png);
        await writer.StoreAsync();
        writer.DetachStream();
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var bitmap = await decoder.GetSoftwareBitmapAsync();
        if (bitmap.BitmapPixelFormat != BitmapPixelFormat.Bgra8 || bitmap.BitmapAlphaMode == BitmapAlphaMode.Straight)
        {
            bitmap = SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        }

        var result = await engine.RecognizeAsync(bitmap);
        return result.Text ?? "";
    }

    public static string? FindTesseract()
    {
        var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtlasCaptureStudio", "tesseract", "tesseract.exe");
        if (File.Exists(local))
        {
            return local;
        }

        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory.Trim().Trim('"'), "tesseract.exe");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static async Task<string> RunTesseractAsync(string exe, byte[] png, string language, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "atlas-ocr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var image = Path.Combine(directory, "page.png");
        await File.WriteAllBytesAsync(image, png, cancellationToken).ConfigureAwait(false);
        try
        {
            var tessdata = Path.Combine(Path.GetDirectoryName(exe)!, "tessdata");
            var args = TesseractCommands.Build(image, language, Directory.Exists(tessdata) ? tessdata : "");
            var start = new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            foreach (var arg in args)
            {
                start.ArgumentList.Add(arg);
            }

            using var process = Process.Start(start) ?? throw new InvalidOperationException("Tesseract did not start.");
            var stdout = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                var error = await process.StandardError.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? "Tesseract failed." : error.Trim());
            }

            return stdout;
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
