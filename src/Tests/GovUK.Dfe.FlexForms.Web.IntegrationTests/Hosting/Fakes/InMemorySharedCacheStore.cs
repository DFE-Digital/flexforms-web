using GovUK.Dfe.FlexForms.Infrastructure.Caching;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting.Fakes;

/// <summary>
/// The shared (Redis) level of <see cref="TwoLevelCache"/>, kept in memory with the same semantics as the
/// <see cref="RedisSharedCacheStore"/> scripts: a write stores the value only while the key's version is the one
/// the fill read, and leaves the version alone; an invalidation gives the key a new version and deletes the value,
/// even when the key had no value, so a fill that read before it cannot write afterwards.
/// </summary>
public sealed class InMemorySharedCacheStore : ISharedCacheStore
{
    private readonly Dictionary<string, byte[]> _values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _versions = new(StringComparer.Ordinal);
    private readonly Lock _sync = new();

    public Task<SharedCacheEntry> ReadAsync(string cacheKey)
    {
        lock (_sync)
        {
            return Task.FromResult(new SharedCacheEntry(
                _values.TryGetValue(cacheKey, out var value) ? value.ToArray() : null,
                _versions.GetValueOrDefault(cacheKey)));
        }
    }

    public Task<bool> WriteIfUnchangedAsync(string cacheKey, byte[] value, string? expectedVersion, TimeSpan expiry)
    {
        lock (_sync)
        {
            if (_versions.GetValueOrDefault(cacheKey) != expectedVersion)
            {
                return Task.FromResult(false);
            }

            _values[cacheKey] = value.ToArray();
            return Task.FromResult(true);
        }
    }

    public Task InvalidateAsync(string cacheKey)
    {
        lock (_sync)
        {
            _versions[cacheKey] = Guid.NewGuid().ToString("N");
            _values.Remove(cacheKey);
        }

        return Task.CompletedTask;
    }
}
