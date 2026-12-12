using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using AtlasCaptureStudio.Controls;
using AtlasCaptureStudio.Core.Ffmpeg;
using AtlasCaptureStudio.Core.Output;
using Microsoft.Win32;

namespace AtlasCaptureStudio.Services;

public interface IUserDialogs
{
    string[]? PickOpenFiles(string title, string filter);
    string? PickFile(string title, string filter);
    string? PickFolder(string title);
    void OpenFolder(string path);
    void Alert(string message);
}

public interface ICaptureHost
{
    void HideForCapture();
    void RestoreAfterCapture();
    Task<ScreenRect?> PickRegionAsync();
    void CopyPng(byte[] png);
    void CopyText(string text);
    byte[]? ReadClipboardPng();
    string? ReadClipboardText();
    nint Handle { get; }
}

public readonly record struct ScreenRect(int X, int Y, int Width, int Height);

public sealed class WindowsDialogs : IUserDialogs
{
    public string[]? PickOpenFiles(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, Multiselect = true, CheckFileExists = true };
        return dialog.ShowDialog() == true ? dialog.FileNames : null;
    }

    public string? PickFile(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, Multiselect = false, CheckFileExists = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = "\"" + path + "\"",
            UseShellExecute = true,
        });
    }

    public void Alert(string message) =>
        MessageBox.Show(message, "Atlas Capture Studio", MessageBoxButton.OK, MessageBoxImage.Information);
}

public sealed class CaptureHost : ICaptureHost
{
    private Window? _window;
    private DateTime _ignoreUntil;

    public nint Handle => _window is null ? 0 : new WindowInteropHelper(_window).Handle;

    public void Attach(Window window) => _window = window;

    public void HideForCapture()
    {
        if (_window is null)
        {
            return;
        }

        _window.WindowState = WindowState.Minimized;
    }

    public void RestoreAfterCapture()
    {
        if (_window is null)
        {
            return;
        }

        _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    public Task<ScreenRect?> PickRegionAsync() => RegionOverlayWindow.PickAsync();

    public void CopyPng(byte[] png)
    {
        _ignoreUntil = DateTime.UtcNow.AddMilliseconds(500);
        Clipboard.SetImage(BitmapUtil.FromPng(png));
    }

    public void CopyText(string text)
    {
        _ignoreUntil = DateTime.UtcNow.AddMilliseconds(500);
        Clipboard.SetText(text);
    }

    public byte[]? ReadClipboardPng()
    {
        if (IgnoreClipboard || !Clipboard.ContainsImage())
        {
            return null;
        }

        var image = Clipboard.GetImage();
        return image is null ? null : BitmapUtil.ToPng(image);
    }

    public string? ReadClipboardText()
    {
        if (IgnoreClipboard || !Clipboard.ContainsText())
        {
            return null;
        }

        return Clipboard.GetText();
    }

    public bool IgnoreClipboard => DateTime.UtcNow < _ignoreUntil;
}

public static class BitmapUtil
{
    public static BitmapSource FromPng(byte[] png)
    {
        using var stream = new MemoryStream(png);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    public static byte[] ToPng(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}

public static class ThemeSettings
{
    public static bool LoadDark()
    {
        try
        {
            var path = Path.Combine(FfmpegLocator.AppDataRoot(), "settings.json");
            if (!File.Exists(path))
            {
                return true;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty("theme", out var theme)
                ? !string.Equals(theme.GetString(), "light", StringComparison.OrdinalIgnoreCase)
                : true;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    public static void Save(bool dark)
    {
        var root = FfmpegLocator.AppDataRoot();
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "settings.json"), dark ? "{\"theme\":\"dark\"}\n" : "{\"theme\":\"light\"}\n");
    }
}

public static class ThemeManager
{
    public static void Apply(bool dark)
    {
        var merged = Application.Current.Resources.MergedDictionaries;
        ResourceDictionary? existing = null;
        foreach (var dictionary in merged)
        {
            if (dictionary.Source?.OriginalString.Contains("Colors.", StringComparison.Ordinal) == true)
            {
                existing = dictionary;
            }
        }

        if (existing is not null)
        {
            merged.Remove(existing);
        }

        var source = dark ? "Themes/Colors.Dark.xaml" : "Themes/Colors.Light.xaml";
        merged.Insert(0, new ResourceDictionary { Source = new Uri(source, UriKind.Relative) });
    }
}

public sealed class FfmpegDownloadService
{
    private static readonly HttpClient Http = CreateClient();

    public async Task<FfmpegLocation> DownloadAsync(IProgress<double>? progress, CancellationToken cancellationToken)
    {
        Exception? last = null;
        foreach (var url in FfmpegReleaseSources.WindowsZipUrls)
        {
            var zip = Path.Combine(Path.GetTempPath(), "atlas-capture-ffmpeg-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                await DownloadFileAsync(url, zip, progress, cancellationToken).ConfigureAwait(false);
                if (new FileInfo(zip).Length < 1_000_000)
                {
                    throw new InvalidDataException("The download was too small to be an FFmpeg build.");
                }

                progress?.Report(96);
                return FfmpegInstaller.InstallFromZip(zip, FfmpegLocator.DefaultInstallDirectory());
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                last = ex;
            }
            finally
            {
                OutputPaths.DeleteQuiet(zip);
            }
        }

        throw new InvalidOperationException("Could not download the LGPL FFmpeg build. Check the connection and try again.", last);
    }

    private static async Task DownloadFileAsync(Uri url, string destination, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var output = File.Create(destination);
        var buffer = new byte[81920];
        long readTotal = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            readTotal += read;
            if (total is > 0)
            {
                progress?.Report(Math.Clamp(readTotal * 90d / total.Value, 0, 90));
            }
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("AtlasCaptureStudio/1.0 (+https://netsecatlas.com)");
        return client;
    }
}
