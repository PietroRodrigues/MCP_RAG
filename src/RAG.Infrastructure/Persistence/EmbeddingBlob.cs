using System.Buffers.Binary;

namespace RAG.Infrastructure.Persistence;

/// <summary>
/// Serialização de vetores em BLOB <c>float[]</c> little-endian, usada por fragments e memórias.
/// Vetor vazio é representado como NULL, distinguindo "sem vetor" de "vetor de zeros".
/// </summary>
internal static class EmbeddingBlob
{
    public static object ToParameter(ReadOnlyMemory<float> embedding) =>
        embedding.IsEmpty ? DBNull.Value : ToBlob(embedding);

    public static byte[] ToBlob(ReadOnlyMemory<float> embedding)
    {
        var values = embedding.Span;
        var bytes = new byte[values.Length * sizeof(float)];

        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(index * sizeof(float)), values[index]);
        }

        return bytes;
    }

    public static ReadOnlyMemory<float> FromBlob(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return ReadOnlyMemory<float>.Empty;
        }

        var count = bytes.Length / sizeof(float);
        var values = new float[count];

        for (var index = 0; index < count; index++)
        {
            values[index] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(index * sizeof(float)));
        }

        return values;
    }
}
