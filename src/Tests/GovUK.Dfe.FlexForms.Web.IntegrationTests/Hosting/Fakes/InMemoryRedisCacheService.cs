using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using GovUK.Dfe.CoreLibs.Caching.Interfaces;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting.Fakes;

/// <summary>
/// Stands in for the CoreLibs Redis cache. The CoreLibs session, distributed-cache and token-cache
/// adapters run unchanged on top of it, so only the network hop to Redis is replaced.
/// </summary>
public sealed class InMemoryRedisCacheService(TimeProvider timeProvider) : IAdvancedRedisCacheService
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public Type CacheType => typeof(IRedisCacheType);

    public async Task<T> GetOrAddAsync<T>(
        string cacheKey,
        Func<Task<T>> fetchFunction,
        string methodName,
        CancellationToken cancellationToken = default)
    {
        if (TryGet(cacheKey, out var entry) && entry.Value is T cached)
        {
            return cached;
        }

        var value = await fetchFunction();
        _entries[cacheKey] = new Entry(value, Expires: null);
        return value;
    }

    public Task<T?> GetAsync<T>(string cacheKey)
        => Task.FromResult(TryGet(cacheKey, out var entry) && entry.Value is T value ? value : default);

    public void Remove(string cacheKey) => _entries.TryRemove(cacheKey, out _);

    public Task SetRawAsync(string key, byte[] value, TimeSpan expiry)
    {
        _entries[key] = new Entry(value.ToArray(), timeProvider.GetUtcNow() + expiry);
        return Task.CompletedTask;
    }

    public Task<byte[]?> GetRawAsync(string key)
        => Task.FromResult(TryGet(key, out var entry) && entry.Value is byte[] bytes ? bytes.ToArray() : null);

    public Task RemoveAsync(string key)
    {
        Remove(key);
        return Task.CompletedTask;
    }

    public Task RemoveByPatternAsync(string pattern)
    {
        var regex = new Regex("^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$");
        foreach (var key in _entries.Keys.Where(k => regex.IsMatch(k)))
        {
            _entries.TryRemove(key, out _);
        }

        return Task.CompletedTask;
    }

    private bool TryGet(string key, out Entry entry)
    {
        if (!_entries.TryGetValue(key, out entry!))
        {
            return false;
        }

        if (entry.Expires is { } expires && expires <= timeProvider.GetUtcNow())
        {
            _entries.TryRemove(key, out _);
            return false;
        }

        return true;
    }

    private sealed record Entry(object? Value, DateTimeOffset? Expires);
}
