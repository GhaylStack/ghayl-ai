using System.Diagnostics;
using GhaylAI.Framework.Caching.Telemetry;
using Microsoft.Extensions.Caching.Hybrid;

namespace GhaylAI.Framework.Caching;

/// <summary>
/// <see cref="HybridCache"/> decorator that records OpenTelemetry metrics and spans for every
/// operation. The inner cache is the regular <see cref="HybridCache"/> registered by
/// <c>AddHybridCache</c>; this type wraps it transparently so consumers inject <c>HybridCache</c>
/// as usual and get observability for free.
/// </summary>
/// <remarks>
/// Hit/miss attribution is done by wrapping the factory delegate with a flag and recording
/// based on whether the flag flipped. L1 and L2 hits are both counted as "hit" â€” HybridCache
/// does not surface which layer served the read. Factory duration is recorded only on a miss.
/// </remarks>
internal sealed class ObservableHybridCache : HybridCache
{
    private readonly HybridCache _inner;

    public ObservableHybridCache(HybridCache inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    public override async ValueTask<T> GetOrCreateAsync<TState, T>(
        string key,
        TState state,
        Func<TState, CancellationToken, ValueTask<T>> factory,
        HybridCacheEntryOptions? options = null,
        IEnumerable<string>? tags = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(factory);

        // Without subscribers the decorator has nothing to measure. Preserve the original
        // state and delegate so the inner cache can use its allocation-free hit path.
        if (!CachingTelemetry.ActivitySource.HasListeners() && !CachingTelemetry.Hits.Enabled
            && !CachingTelemetry.Misses.Enabled && !CachingTelemetry.FactoryDurationMs.Enabled)
        {
            return await _inner.GetOrCreateAsync(key, state, factory, options, tags, cancellationToken).ConfigureAwait(false);
        }

        using var activity = CachingTelemetry.ActivitySource.StartActivity(
            "cache.get_or_create",
            ActivityKind.Internal);
        activity?.SetTag("cache.system", "ghayl.hybrid");
        activity?.SetTag("cache.key.length", key.Length);

        // Wrap the factory so we can record hit/miss and factory duration without allocating a
        // closure over caller state â€” the caller's state flows through the TState parameter.
        var wrappedState = new FactoryWrapperState<TState, T>(state, factory, Invoked: false);
        var wrapperBox = new StrongBox<FactoryWrapperState<TState, T>>(wrappedState);

        T result;
        try
        {
            result = await _inner.GetOrCreateAsync(
                key,
                wrapperBox,
                static async (box, ct) =>
                {
                    long started = Stopwatch.GetTimestamp();
                    box.Value.Invoked = true;
                    try
                    {
                        return await box.Value.Factory(box.Value.State, ct).ConfigureAwait(false);
                    }
                    finally
                    {
                        CachingTelemetry.FactoryDurationMs.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                    }
                },
                options,
                tags,
                cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw;
        }

        if (wrapperBox.Value.Invoked)
        {
            CachingTelemetry.Misses.Add(1);
            activity?.SetTag("cache.hit", false);
        }
        else
        {
            CachingTelemetry.Hits.Add(1);
            activity?.SetTag("cache.hit", true);
        }

        return result;
    }

    public override async ValueTask SetAsync<T>(
        string key,
        T value,
        HybridCacheEntryOptions? options = null,
        IEnumerable<string>? tags = null,
        CancellationToken cancellationToken = default)
    {
        using var activity = CachingTelemetry.ActivitySource.StartActivity(
            "cache.set",
            ActivityKind.Internal);
        activity?.SetTag("cache.system", "ghayl.hybrid");
        activity?.SetTag("cache.key.length", key.Length);

        try
        {
            await _inner.SetAsync(key, value, options, tags, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
    }

    public override async ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        using var activity = CachingTelemetry.ActivitySource.StartActivity(
            "cache.remove",
            ActivityKind.Internal);
        activity?.SetTag("cache.system", "ghayl.hybrid");
        activity?.SetTag("cache.key.length", key.Length);
        CachingTelemetry.Invalidations.Add(1);

        try
        {
            await _inner.RemoveAsync(key, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
    }

    public override ValueTask RemoveAsync(IEnumerable<string> keys, CancellationToken cancellationToken = default)
    {
        CachingTelemetry.Invalidations.Add(1);
        return _inner.RemoveAsync(keys, cancellationToken);
    }

    public override async ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
    {
        using var activity = CachingTelemetry.ActivitySource.StartActivity(
            "cache.remove_by_tag",
            ActivityKind.Internal);
        activity?.SetTag("cache.system", "ghayl.hybrid");
        activity?.SetTag("cache.tag.length", tag.Length);
        CachingTelemetry.Invalidations.Add(1);

        try
        {
            await _inner.RemoveByTagAsync(tag, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
    }

    public override ValueTask RemoveByTagAsync(IEnumerable<string> tags, CancellationToken cancellationToken = default)
    {
        CachingTelemetry.Invalidations.Add(1);
        return _inner.RemoveByTagAsync(tags, cancellationToken);
    }

    // State flows through TState to avoid a per-call closure; the StrongBox observes the
    // "factory invoked?" flag after the inner call (HybridCache doesn't surface hit/miss).
    private struct FactoryWrapperState<TState, T>
    {
        public FactoryWrapperState(TState state, Func<TState, CancellationToken, ValueTask<T>> factory, bool Invoked)
        {
            State = state;
            Factory = factory;
            this.Invoked = Invoked;
        }

        public TState State;
        public Func<TState, CancellationToken, ValueTask<T>> Factory;
        public bool Invoked;
    }

    /// <summary>Minimal reference-type box so the struct state can be observed post-call.</summary>
    private sealed class StrongBox<T>
    {
        public T Value;
        public StrongBox(T value) => Value = value;
    }
}
