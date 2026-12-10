using System.Buffers.Binary;
using GhaylAI.Framework.Core.Exceptions;

namespace GhaylAI.Modules.Knowledge.Services;

internal static class KnowledgeIndexVectors
{
    internal static byte[] Pack(IReadOnlyList<float[]> vectors, int dimensions)
    {
        ValidateShape(vectors.Count, dimensions);
        var result = new byte[vectors.Count * dimensions * sizeof(float)];
        int offset = 0;
        foreach (var vector in vectors)
        {
            if (vector.Length != dimensions) throw Unavailable();
            ValidateVector(vector);
            foreach (float value in vector)
            {
                BinaryPrimitives.WriteSingleLittleEndian(result.AsSpan(offset), value);
                offset += sizeof(float);
            }
        }
        return result;
    }

    internal static float[][] Unpack(byte[] bytes, int dimensions)
    {
        if (dimensions is < 1 or > 4096 || bytes.Length % (dimensions * sizeof(float)) != 0)
            throw Unavailable();
        int windows = bytes.Length / (dimensions * sizeof(float));
        ValidateShape(windows, dimensions);
        var vectors = new float[windows][];
        int offset = 0;
        for (int window = 0; window < windows; window++)
        {
            var vector = new float[dimensions];
            for (int position = 0; position < dimensions; position++)
            {
                vector[position] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(offset));
                offset += sizeof(float);
            }
            ValidateVector(vector);
            vectors[window] = vector;
        }
        return vectors;
    }

    private static void ValidateShape(int windows, int dimensions)
    {
        if (windows is < 1 or > 16 || dimensions is < 1 or > 4096) throw Unavailable();
    }

    private static void ValidateVector(float[] vector)
    {
        if (vector.Any(value => !float.IsFinite(value)) || vector.All(value => value == 0)) throw Unavailable();
    }

    private static CustomException Unavailable() => KnowledgeValidation.Unavailable("The index contains an invalid passage vector.");
}