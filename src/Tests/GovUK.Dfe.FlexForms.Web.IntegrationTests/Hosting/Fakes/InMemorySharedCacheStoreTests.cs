namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting.Fakes;

/// <summary>
/// The host's in-memory shared cache must keep <c>ISharedCacheStore</c>'s contract, or page tests could pass
/// on a cache that lets a fill write data an invalidation already replaced.
/// </summary>
public sealed class InMemorySharedCacheStoreTests
{
    private const string Key = "template-schema:alpha";
    private static readonly TimeSpan Expiry = TimeSpan.FromMinutes(5);
    private readonly InMemorySharedCacheStore _store = new();

    [Fact]
    public async Task AFillThatReadAnEmptyKey_ShouldNotWrite_AfterAnInvalidation()
    {
        var read = await _store.ReadAsync(Key);

        await _store.InvalidateAsync(Key);
        var written = await _store.WriteIfUnchangedAsync(Key, [1], read.Version, Expiry);

        Assert.Null(read.Version);
        Assert.False(written);
        Assert.Null((await _store.ReadAsync(Key)).Value);
    }

    [Fact]
    public async Task AFillThatReadAVersion_ShouldNotWrite_AfterAnotherInvalidation()
    {
        await _store.InvalidateAsync(Key);
        var read = await _store.ReadAsync(Key);

        await _store.InvalidateAsync(Key);
        var written = await _store.WriteIfUnchangedAsync(Key, [1], read.Version, Expiry);

        Assert.NotNull(read.Version);
        Assert.False(written);
        Assert.Null((await _store.ReadAsync(Key)).Value);
    }

    [Fact]
    public async Task AWrite_ShouldStoreTheValue_AndKeepTheVersion()
    {
        await _store.InvalidateAsync(Key);
        var read = await _store.ReadAsync(Key);

        var written = await _store.WriteIfUnchangedAsync(Key, [7], read.Version, Expiry);
        var after = await _store.ReadAsync(Key);

        Assert.True(written);
        Assert.Equal(new byte[] { 7 }, after.Value);
        Assert.Equal(read.Version, after.Version);
    }

    [Fact]
    public async Task AnInvalidation_ShouldDeleteTheValue_AndGiveANewVersion()
    {
        await _store.WriteIfUnchangedAsync(Key, [7], null, Expiry);
        var before = await _store.ReadAsync(Key);

        await _store.InvalidateAsync(Key);
        var after = await _store.ReadAsync(Key);

        Assert.Null(after.Value);
        Assert.NotNull(after.Version);
        Assert.NotEqual(before.Version, after.Version);
    }
}
