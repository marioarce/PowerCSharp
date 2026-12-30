using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Abstractions;
using PowerCSharp.Feature.Cache.BitFaster;

namespace PowerCSharp.Feature.Cache.Tests;

/// <summary>
/// Tests that <see cref="BitFasterCacheService"/> honors the per-entry time-to-live.
/// </summary>
public class BitFasterCacheExpiryTests
{
    private static readonly TimeSpan ShortTtl = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan LongTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PastShortTtl = TimeSpan.FromMilliseconds(200);

    private static ICacheService CreateCache()
        => new BitFasterCacheService(
            Options.Create(new BitFasterCacheOptions { Capacity = 128 }),
            NullLogger<BitFasterCacheService>.Instance);

    [Fact]
    public async Task Expired_Entry_Is_Not_Returned()
    {
        var cache = CreateCache();
        cache.Set("key", "value", ShortTtl);

        await Task.Delay(PastShortTtl);

        Assert.False(cache.TryGet<string>("key", out _));
        Assert.Null(cache.Get<string>("key"));
        Assert.Null(await cache.GetAsync<string>("key"));
    }

    [Fact]
    public async Task Entry_Is_Returned_Before_It_Expires_Or_Without_Ttl()
    {
        var cache = CreateCache();
        cache.Set("long", "value", LongTtl);
        cache.Set("none", "value");

        await Task.Delay(PastShortTtl);

        Assert.Equal("value", cache.Get<string>("long"));
        Assert.Equal("value", cache.Get<string>("none"));
    }

    [Fact]
    public async Task GetWithResult_Reports_Expired_Entry()
    {
        var cache = CreateCache();
        cache.Set("key", "value", ShortTtl);

        await Task.Delay(PastShortTtl);
        var result = cache.GetWithResult<string>("key");

        Assert.False(result.IsSuccess);
        Assert.True(result.IsExpired);
        Assert.NotNull(result.Metadata);
        Assert.True(result.Metadata.IsExpired);
    }

    [Fact]
    public async Task GetOrCreate_Calls_Factory_Again_After_Expiry()
    {
        var cache = CreateCache();
        var calls = 0;

        Assert.Equal(1, cache.GetOrCreate("key", () => ++calls, ShortTtl));
        await Task.Delay(PastShortTtl);

        Assert.Equal(2, cache.GetOrCreate("key", () => ++calls, LongTtl));
        Assert.Equal(2, cache.GetOrCreate("key", () => ++calls, LongTtl));
    }

    [Fact]
    public async Task GetOrCreateAsync_Calls_Factory_Again_After_Expiry()
    {
        var cache = CreateCache();
        var calls = 0;

        Assert.Equal(1, await cache.GetOrCreateAsync("key", () => Task.FromResult(++calls), ShortTtl));
        await Task.Delay(PastShortTtl);

        Assert.Equal(2, await cache.GetOrCreateAsync("key", () => Task.FromResult(++calls), LongTtl));
        Assert.Equal(2, await cache.GetOrCreateAsync("key", () => Task.FromResult(++calls), LongTtl));
    }

    [Fact]
    public async Task Set_Replaces_The_Previous_Expiry()
    {
        var cache = CreateCache();
        cache.Set("extended", "old", ShortTtl);
        cache.Set("extended", "new", LongTtl);
        cache.Set("cleared", "old", ShortTtl);
        cache.Set("cleared", "new");

        await Task.Delay(PastShortTtl);

        Assert.Equal("new", cache.Get<string>("extended"));
        Assert.Equal("new", cache.Get<string>("cleared"));
    }

    [Fact]
    public async Task GetKeys_Leaves_Out_Expired_Entries()
    {
        var cache = CreateCache();
        cache.Set("expired", "value", ShortTtl);
        cache.Set("active", "value", LongTtl);

        await Task.Delay(PastShortTtl);

        Assert.Equal(new[] { "active" }, cache.GetKeys(default));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Non_Positive_Ttl_Expires_Immediately(int seconds)
    {
        var cache = CreateCache();

        cache.Set("key", "value", TimeSpan.FromSeconds(seconds));

        Assert.False(cache.TryGet<string>("key", out _));
    }
}
