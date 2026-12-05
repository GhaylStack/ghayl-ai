using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace GhaylAI.Modules.Knowledge.Services;

internal static class MeetingAudio
{
    internal const int SampleRate = 16_000;
    internal const int BytesPerSecond = SampleRate * 2;

    internal static double ReadPcmWaveDuration(string path, int maxDurationSeconds)
    {
        using var file = File.OpenRead(path);
        Span<byte> header = stackalloc byte[12];
        if (file.Length < 44 || file.Read(header) != 12 || !header[..4].SequenceEqual("RIFF"u8) ||
            !header[8..].SequenceEqual("WAVE"u8) || BinaryPrimitives.ReadUInt32LittleEndian(header[4..8]) + 8L != file.Length)
            throw KnowledgeValidation.Invalid("Use a valid PCM 16-bit mono 16 kHz WAV file, or enable local ffmpeg conversion.");
        bool validFormat = false;
        long dataBytes = -1;
        Span<byte> chunkHeader = stackalloc byte[8];
        Span<byte> format = stackalloc byte[16];
        while (file.Position < file.Length)
        {
            if (file.Length - file.Position < 8 || file.Read(chunkHeader) != 8)
                throw KnowledgeValidation.Invalid("The audio file is malformed or truncated.");
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(chunkHeader[4..]);
            long next = file.Position + length + (length % 2);
            if (next > file.Length) throw KnowledgeValidation.Invalid("The audio file is malformed or truncated.");
            if (chunkHeader[..4].SequenceEqual("fmt "u8))
            {
                if (validFormat || length < 16 || file.Read(format) != 16 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(format) != 1 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(format[2..]) != 1 ||
                    BinaryPrimitives.ReadUInt32LittleEndian(format[4..]) != SampleRate ||
                    BinaryPrimitives.ReadUInt32LittleEndian(format[8..]) != BytesPerSecond ||
                    BinaryPrimitives.ReadUInt16LittleEndian(format[12..]) != 2 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(format[14..]) != 16)
                    throw KnowledgeValidation.Invalid("Use a valid PCM 16-bit mono 16 kHz WAV file, or enable local ffmpeg conversion.");
                validFormat = true;
            }
            else if (chunkHeader[..4].SequenceEqual("data"u8))
            {
                if (dataBytes >= 0 || length == 0 || length % 2 != 0)
                    throw KnowledgeValidation.Invalid("The audio file is malformed or truncated.");
                dataBytes = length;
            }
            file.Position = next;
        }
        if (!validFormat || dataBytes <= 0) throw KnowledgeValidation.Invalid("The audio file is malformed or truncated.");
        double duration = dataBytes / (double)BytesPerSecond;
        if (duration > maxDurationSeconds) throw KnowledgeValidation.Invalid("The audio exceeds the configured duration limit.");
        return duration;
    }
}

internal sealed class MeetingTemporaryDirectory : IDisposable
{
    internal string Path { get; }

    internal MeetingTemporaryDirectory()
    {
        var directory = Directory.CreateTempSubdirectory("ghayl-meeting-");
        Path = directory.FullName;
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    internal FileStream CreateFile(string name)
    {
        var options = new FileStreamOptions { Access = FileAccess.Write, Mode = FileMode.CreateNew, Share = FileShare.None,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(System.IO.Path.Combine(Path, name), options);
    }

    [SuppressMessage("Major Code Smell", "S3877:Exceptions should not be thrown from unexpected methods",
        Justification = "A private audio cleanup failure must be reported; a successful result must not conceal retained recordings.")]
    public void Dispose()
    {
        try { Directory.Delete(Path, true); }
        catch (IOException) { throw KnowledgeValidation.Unavailable("Temporary audio cleanup failed. Contact the administrator."); }
        catch (UnauthorizedAccessException) { throw KnowledgeValidation.Unavailable("Temporary audio cleanup failed. Contact the administrator."); }
    }
}
