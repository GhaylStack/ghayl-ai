using System.ComponentModel;
using System.Diagnostics;

namespace GhaylAI.Modules.Knowledge.Services;

public sealed record MeetingProcessRequest(string Executable, IReadOnlyList<string> Arguments, string WorkingDirectory,
    int TimeoutSeconds, string OutputPath, long MaxOutputBytes, bool FailureIsInvalidInput = false);

public interface IMeetingProcessRunner
{
    Task RunAsync(MeetingProcessRequest request, CancellationToken ct);
}

public sealed class MeetingProcessRunner : IMeetingProcessRunner
{
    private const int MaxConsoleCharacters = 2 * 1024 * 1024;

    public async Task RunAsync(MeetingProcessRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(request.TimeoutSeconds));
        using var process = new Process { StartInfo = new ProcessStartInfo
        {
            FileName = request.Executable, WorkingDirectory = request.WorkingDirectory, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, CreateNoWindow = true,
        } };
        foreach (string argument in request.Arguments) process.StartInfo.ArgumentList.Add(argument);
        // The decoder does not need application connection strings, tokens, or inherited credentials.
        process.StartInfo.Environment.Clear();
        process.StartInfo.Environment["LANG"] = "C.UTF-8";
        process.StartInfo.Environment["TMPDIR"] = request.WorkingDirectory;
        process.StartInfo.Environment["TMP"] = request.WorkingDirectory;
        process.StartInfo.Environment["TEMP"] = request.WorkingDirectory;
        if (OperatingSystem.IsWindows()) process.StartInfo.Environment["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot");
        bool started = false;
        try
        {
            started = process.Start();
            if (!started) throw KnowledgeFaults.AudioToolStart();
            process.StandardInput.Close();
            // Kill at cancellation, before awaiting pipe readers: a native process can otherwise
            // keep a redirected pipe open on platforms where cancellation cannot interrupt that read.
            using var interrupt = deadline.Token.Register(() => KillForCancellation(process));
            await Task.WhenAll(process.WaitForExitAsync(deadline.Token),
                DrainAsync(process.StandardOutput, deadline), DrainAsync(process.StandardError, deadline),
                MonitorOutputAsync(process, request, deadline)).ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                if (request.FailureIsInvalidInput)
                    throw KnowledgeFaults.AudioDecoder();
                throw KnowledgeFaults.AudioToolFailure();
            }
            if (File.Exists(request.OutputPath) && new FileInfo(request.OutputPath).Length > request.MaxOutputBytes)
                throw KnowledgeFaults.AudioOutputLimit();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw KnowledgeFaults.AudioProcessingLimit();
        }
        catch (Win32Exception)
        {
            throw KnowledgeFaults.AudioToolStart();
        }
        finally
        {
            if (started) await StopProcessAsync(process).ConfigureAwait(false);
        }
    }

    private static void KillForCancellation(Process process)
    {
        try { if (!process.HasExited) process.Kill(true); }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            // The awaited termination path below retries if still alive and reports a bounded failure.
        }
    }

    private static async Task StopProcessAsync(Process process)
    {
        if (process.HasExited) return;
        try { process.Kill(true); }
        catch (InvalidOperationException) when (process.HasExited)
        {
            // The child can exit between the HasExited check and Kill; it still gets awaited below.
        }
        using var termination = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try { await process.WaitForExitAsync(termination.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (termination.IsCancellationRequested)
        {
            throw KnowledgeFaults.AudioProcessStop();
        }
    }

    private static async Task DrainAsync(StreamReader stream, CancellationTokenSource deadline)
    {
        var buffer = new char[4096];
        int total = 0;
        int count;
        while ((count = await stream.ReadAsync(buffer.AsMemory(), deadline.Token).ConfigureAwait(false)) != 0)
        {
            total += count;
            if (total > MaxConsoleCharacters)
            {
                await deadline.CancelAsync().ConfigureAwait(false);
                throw new OperationCanceledException(deadline.Token);
            }
        }
    }

    private static async Task MonitorOutputAsync(Process process, MeetingProcessRequest request, CancellationTokenSource deadline)
    {
        while (!process.HasExited)
        {
            if (File.Exists(request.OutputPath) && new FileInfo(request.OutputPath).Length > request.MaxOutputBytes)
            {
                await deadline.CancelAsync().ConfigureAwait(false);
                throw new OperationCanceledException(deadline.Token);
            }
            await Task.Delay(100, deadline.Token).ConfigureAwait(false);
        }
    }
}
