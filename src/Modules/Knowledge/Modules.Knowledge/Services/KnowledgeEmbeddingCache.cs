using Microsoft.Extensions.Caching.Memory;

namespace GhaylAI.Modules.Knowledge.Services;

/// <summary>Bounded, expiring vectors only. Every lookup follows fresh SQL authorization and revision checks.</summary>
public sealed class KnowledgeEmbeddingCache : IDisposable
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 32 * 1024 * 1024 });

    internal bool TryGet(string key, out IReadOnlyList<float[]>? vectors) => _cache.TryGetValue(key, out vectors);

    internal void Set(string key, IReadOnlyList<float[]> vectors)
    {
        ArgumentNullException.ThrowIfNull(vectors);
        _cache.Set(key, vectors, new MemoryCacheEntryOptions
        {
            Size = vectors.Sum(vector => (long)vector.Length * sizeof(float)) + key.Length * sizeof(char),
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15),
        });
    }

    public void Dispose() => _cache.Dispose();
}
