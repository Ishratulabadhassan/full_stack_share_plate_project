using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Microsoft.Extensions.Caching.Memory;
using SharePlate.Application.Abstractions;

namespace SharePlate.Infrastructure.Services;

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}

/// <summary>
/// Cache strategy: IMemoryCache with an absolute expiry per entry (TTL) plus explicit
/// invalidation by key prefix when data changes. Keys are tracked so prefixes can be removed.
/// </summary>
public sealed class MemoryCacheService(IMemoryCache cache) : ICacheService
{
    private readonly ConcurrentDictionary<string, byte> _keys = new();

    public async Task<T> GetOrCreateAsync<T>(string key, TimeSpan ttl, Func<Task<T>> factory)
    {
        if (cache.TryGetValue(key, out T? cached) && cached is not null) return cached;

        var value = await factory();
        var entryOptions = new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl };
        entryOptions.RegisterPostEvictionCallback((k, _, reason, _) =>
        {
            if (reason != EvictionReason.Replaced) _keys.TryRemove(k.ToString()!, out _);
        });
        cache.Set(key, value, entryOptions);
        _keys[key] = 0;
        return value;
    }

    public void Remove(string key)
    {
        cache.Remove(key);
        _keys.TryRemove(key, out _);
    }

    public void RemoveByPrefix(string prefix)
    {
        foreach (var key in _keys.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
            Remove(key);
    }
}

/// <summary>
/// Queue strategy: an in-process bounded Channel. Use cases write donation ids (producer);
/// MatchingWorker reads them (consumer) so AI calls never block an HTTP request.
/// </summary>
public sealed class ChannelMatchingQueue : IMatchingQueue, IMatchingQueueReader
{
    private readonly Channel<Guid> _channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(500)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true
    });

    public ValueTask EnqueueAsync(Guid donationId, CancellationToken ct = default) => _channel.Writer.WriteAsync(donationId, ct);

    public async IAsyncEnumerable<Guid> ReadAllAsync([EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var id in _channel.Reader.ReadAllAsync(ct))
            yield return id;
    }
}
