using System.Collections.Concurrent;
using GovUK.Dfe.FlexForms.Infrastructure.Caching;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting.Fakes;

/// <summary>The shared (Redis) level of <see cref="TwoLevelCache"/>, kept in memory.</summary>
public sealed class InMemorySharedCacheStore : ISharedCacheStore
{
    private readonly ConcurrentDictionary<string, (byte[] Value, string Version)> _entries = new(StringComparer.Ordinal);
    private readonly Lock _writeLock = new();

    public Task<SharedCacheEntry> ReadAsync(string cacheKey)
        => Task.FromResult(_entries.TryGetValue(cacheKey, out var entry)
            ? new SharedCacheEntry(entry.Value.ToArray(), entry.Version)
            : new SharedCacheEntry(null, null));

    public Task<bool> WriteIfUnchangedAsync(string cacheKey, byte[] value, string? expectedVersion, TimeSpan expiry)
    {
        lock (_writeLock)
        {
            var current = _entries.TryGetValue(cacheKey, out var entry) ? entry.Version : null;
            if (current != expectedVersion)
            {
                return Task.FromResult(false);
            }

            _entries[cacheKey] = (value.ToArray(), Guid.NewGuid().ToString("N"));
            return Task.FromResult(true);
        }
    }

    public Task InvalidateAsync(string cacheKey)
    {
        _entries.TryRemove(cacheKey, out _);
        return Task.CompletedTask;
    }
}
