using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace AtlasCaptureStudio.Core.Ffmpeg;

public readonly record struct ProcessLine(bool IsError, string Text);

public sealed record ProcessRequest(string FileName, IReadOnlyList<string> Arguments, string? WorkingDirectory);

public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);

public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(ProcessRequest request, Action<ProcessLine>? onLine, CancellationToken cancellationToken);
}

public sealed class ProcessRunner : IProcessRunner
{
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public Task<ProcessResult> RunAsync(ProcessRequest request, Action<ProcessLine>? onLine, CancellationToken cancellationToken) =>
        RunCoreAsync(request, onLine, writeStop: null, cancellationToken);

    public static FfmpegSession StartSession(ProcessRequest request, Action<ProcessLine>? onLine) =>
        new(request, onLine);

    internal static async Task<ProcessResult> RunCoreAsync(ProcessRequest request, Action<ProcessLine>? onLine, StreamWriter? writeStop, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.FileName))
        {
            throw new ArgumentException("An executable path is required.", nameof(request));
        }

        var start = new ProcessStartInfo
        {
            FileName = request.FileName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8,
        };
        if (!string.IsNullOrWhiteSpace(request.WorkingDirectory))
        {
            start.WorkingDirectory = request.WorkingDirectory;
        }

        foreach (var argument in request.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException($"Could not start '{request.FileName}'.");
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            throw new InvalidOperationException($"Could not start '{request.FileName}'. {ex.Message}", ex);
        }

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var gate = new object();
        process.OutputDataReceived += (_, eventArgs) => Append(eventArgs.Data, stdout, false);
        process.ErrorDataReceived += (_, eventArgs) => Append(eventArgs.Data, stderr, true);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _ = writeStop;

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            process.WaitForExit();
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }

        return new ProcessResult(process.ExitCode, stdout.ToString(), stderr.ToString());

        void Append(string? line, StringBuilder buffer, bool isError)
        {
            if (line is null)
            {
                return;
            }

            lock (gate)
            {
                buffer.AppendLine(line);
                var cap = isError ? 200_000 : 1_000_000;
                if (buffer.Length > cap)
                {
                    buffer.Remove(0, buffer.Length - cap);
                }
            }

            onLine?.Invoke(new ProcessLine(isError, line));
        }
    }

    internal static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
        }

        try
        {
            process.WaitForExit(3000);
        }
        catch (Exception ex) when (ex is InvalidOperationException or SystemException)
        {
        }
    }
}

public sealed class FfmpegSession : IAsyncDisposable
{
    private readonly Process _process;
    private readonly StringBuilder _stdout = new();
    private readonly StringBuilder _stderr = new();
    private readonly TaskCompletionSource<ProcessResult> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _stopped;

    public FfmpegSession(ProcessRequest request, Action<ProcessLine>? onLine)
    {
        var start = new ProcessStartInfo
        {
            FileName = request.FileName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        if (!string.IsNullOrWhiteSpace(request.WorkingDirectory))
        {
            start.WorkingDirectory = request.WorkingDirectory;
        }

        foreach (var argument in request.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        _process = new Process { StartInfo = start, EnableRaisingEvents = true };
        _process.OutputDataReceived += (_, e) => Append(e.Data, _stdout, false, onLine);
        _process.ErrorDataReceived += (_, e) => Append(e.Data, _stderr, true, onLine);
        _process.Exited += (_, _) =>
        {
            try
            {
                _process.WaitForExit();
                _done.TrySetResult(new ProcessResult(_process.ExitCode, _stdout.ToString(), _stderr.ToString()));
            }
            catch (Exception ex)
            {
                _done.TrySetException(ex);
            }
        };

        if (!_process.Start())
        {
            throw new InvalidOperationException($"Could not start '{request.FileName}'.");
        }

        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
    }

    public Task<ProcessResult> Completion => _done.Task;

    public void StopGracefully()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }

        try
        {
            if (!_process.HasExited)
            {
                _process.StandardInput.WriteLine("q");
                _process.StandardInput.Flush();
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            Kill();
        }
    }

    public void Kill()
    {
        Interlocked.Exchange(ref _stopped, 1);
        ProcessRunner.TryKill(_process);
    }

    public async ValueTask DisposeAsync()
    {
        Kill();
        try
        {
            await Completion.WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException or InvalidOperationException)
        {
        }

        _process.Dispose();
    }

    private static void Append(string? line, StringBuilder buffer, bool isError, Action<ProcessLine>? onLine)
    {
        if (line is null)
        {
            return;
        }

        lock (buffer)
        {
            buffer.AppendLine(line);
        }

        onLine?.Invoke(new ProcessLine(isError, line));
    }
}
