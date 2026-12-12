using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace GhaylAI.Modules.Knowledge.Services;

internal sealed record OcrCommand(string Executable, IReadOnlyList<string> Arguments, string WorkingDirectory,
    int OutputCharacterLimit, TimeSpan Timeout, string? OutputFile = null, long OutputFileByteLimit = 0);

internal sealed record OcrCommandResult(int ExitCode, string StandardOutput, string StandardError);

internal interface IOcrProcessRunner
{
    Task<OcrCommandResult> RunAsync(OcrCommand command, CancellationToken ct);
}

/// <summary>Runs only administrator-configured tools; document names and text are never command fragments.</summary>
internal sealed class OcrProcessRunner : IOcrProcessRunner
{
    public async Task<OcrCommandResult> RunAsync(OcrCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        ct.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo
        {
            FileName = command.Executable,
            WorkingDirectory = command.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in command.Arguments) start.ArgumentList.Add(argument);
        start.Environment["OMP_THREAD_LIMIT"] = "1";
        start.Environment["OMP_NUM_THREADS"] = "1";
        using var process = new Process { StartInfo = start };
        try
        {
            if (!process.Start()) throw KnowledgeValidation.Unavailable("The local OCR tool could not start.");
        }
        catch (Win32Exception)
        {
            throw KnowledgeValidation.Unavailable("The local OCR tool is unavailable. Install the configured OCR dependencies.");
        }
        return await CompleteAsync(command, process, ct).ConfigureAwait(false);
    }

    private static async Task<OcrCommandResult> CompleteAsync(OcrCommand command, Process process, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(command.Timeout);
        using var registration = timeout.Token.Register(() => Kill(process));
        try
        {
            return await CaptureAsync(command, process, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await StopAsync(process).ConfigureAwait(false);
            throw KnowledgeValidation.Unavailable("Local OCR timed out. Try fewer pages or a smaller image.");
        }
        catch
        {
            await StopAsync(process).ConfigureAwait(false);
            throw;
        }
        finally { Kill(process); }
    }

    private static async Task<OcrCommandResult> CaptureAsync(OcrCommand command, Process process, CancellationToken ct)
    {
        var output = ReadBoundedAsync(process.StandardOutput, command.OutputCharacterLimit, process, ct);
        var error = ReadBoundedAsync(process.StandardError, 8192, process, ct);
        await Task.WhenAll(output, error, process.WaitForExitAsync(ct), MonitorFileAsync(command, process, ct)).ConfigureAwait(false);
        return new(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
    }

    private static async Task StopAsync(Process process)
    {
        Kill(process);
        // Wait for native handles to close before the owner removes its private workspace.
        using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try { await process.WaitForExitAsync(shutdown.Token).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            throw KnowledgeValidation.Unavailable("The local OCR process could not be stopped.");
        }
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, int maximum, Process process, CancellationToken ct)
    {
        var text = new StringBuilder();
        var buffer = new char[2048];
        int read;
        while ((read = await reader.ReadAsync(buffer, ct).ConfigureAwait(false)) != 0)
        {
            if (text.Length + read > maximum)
            {
                Kill(process);
                throw KnowledgeValidation.Invalid("Local OCR output exceeds the configured extraction limit.");
            }
            text.Append(buffer, 0, read);
        }
        return text.ToString();
    }

    private static async Task MonitorFileAsync(OcrCommand command, Process process, CancellationToken ct)
    {
        if (command.OutputFile is null) return;
        do
        {
            var file = new FileInfo(command.OutputFile);
            if (file.Exists && file.Length > command.OutputFileByteLimit)
            {
                Kill(process);
                throw KnowledgeValidation.Invalid("The rendered OCR page exceeds the configured file limit.");
            }
            if (process.HasExited) return;
            await Task.Delay(50, ct).ConfigureAwait(false);
        } while (true);
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { /* Process already exited. */ }
        catch (Win32Exception) { /* Process exited between checking and signalling. */ }
    }
}
