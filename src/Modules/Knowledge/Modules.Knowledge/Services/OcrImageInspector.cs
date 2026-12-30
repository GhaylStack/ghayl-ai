using System.Buffers.Binary;

namespace GhaylAI.Modules.Knowledge.Services;

internal readonly record struct OcrImageSize(int Width, int Height);

/// <summary>Checks dimensions before a native decoder sees a bounded PNG/JPEG upload.</summary>
internal static class OcrImageInspector
{
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];

    public static OcrImageSize Inspect(ReadOnlySpan<byte> bytes, string extension, OcrOptions settings)
    {
        var size = extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ? ReadPng(bytes) : ReadJpeg(bytes);
        if (size.Width <= 0 || size.Height <= 0 || size.Width > settings.MaxImageDimension || size.Height > settings.MaxImageDimension ||
            (long)size.Width * size.Height > settings.MaxImagePixels)
            throw KnowledgeFaults.OcrImageDimensions();
        return size;
    }

    private static OcrImageSize ReadPng(ReadOnlySpan<byte> bytes)
    {
        var size = ReadPngSize(bytes);
        int offset = 8;
        while (offset <= bytes.Length - 12)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(offset, 4));
            if (length > bytes.Length - offset - 12) throw KnowledgeFaults.ImageFormat();
            var kind = bytes.Slice(offset + 4, 4);
            if (kind.SequenceEqual("acTL"u8))
                throw KnowledgeFaults.AnimatedImage();
            if (offset != 8 && kind.SequenceEqual("IHDR"u8)) throw KnowledgeFaults.ImageFormat();
            if (kind.SequenceEqual("IEND"u8) && length == 0) return size;
            offset += (int)length + 12;
        }
        throw KnowledgeFaults.ImageFormat();
    }

    private static OcrImageSize ReadPngSize(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 33 || !bytes[..8].SequenceEqual(PngSignature) ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes[8..12]) != 13 || !bytes[12..16].SequenceEqual("IHDR"u8))
            throw KnowledgeFaults.ImageFormat();
        uint width = BinaryPrimitives.ReadUInt32BigEndian(bytes[16..20]);
        uint height = BinaryPrimitives.ReadUInt32BigEndian(bytes[20..24]);
        if (width > int.MaxValue || height > int.MaxValue)
            throw KnowledgeFaults.OcrImageDimensions();
        return new((int)width, (int)height);
    }

    private static OcrImageSize ReadJpeg(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 4 || bytes[0] != 0xff || bytes[1] != 0xd8)
            throw KnowledgeFaults.ImageFormat();
        int offset = 2;
        while (TryReadJpegMarker(bytes, ref offset, out byte marker))
        {
            if (marker is 0xd9 or 0xda) break;
            if (marker is 0x01 or >= 0xd0 and <= 0xd7) continue;
            if (!TryReadJpegSegment(bytes, ref offset, marker, out var size)) break;
            if (size is { } dimensions) return dimensions;
        }
        throw KnowledgeFaults.ImageFormat();
    }

    private static bool TryReadJpegMarker(ReadOnlySpan<byte> bytes, ref int offset, out byte marker)
    {
        marker = 0;
        if (offset >= bytes.Length || bytes[offset++] != 0xff) return false;
        while (offset < bytes.Length && bytes[offset] == 0xff) offset++;
        if (offset >= bytes.Length) return false;
        marker = bytes[offset++];
        return true;
    }

    private static bool TryReadJpegSegment(ReadOnlySpan<byte> bytes, ref int offset, byte marker, out OcrImageSize? size)
    {
        size = null;
        if (offset > bytes.Length - 2) return false;
        int length = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset, 2));
        if (length < 2 || length > bytes.Length - offset) return false;
        if (marker is >= 0xc0 and <= 0xcf && marker is not (0xc4 or 0xc8 or 0xcc))
        {
            if (length < 8) return false;
            int height = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 3, 2));
            int width = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 5, 2));
            size = new(width, height);
        }
        offset += length;
        return true;
    }
}
