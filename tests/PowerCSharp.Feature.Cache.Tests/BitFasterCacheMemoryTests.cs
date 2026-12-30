using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Abstractions;
using PowerCSharp.Feature.Cache.BitFaster;

namespace PowerCSharp.Feature.Cache.Tests;

/// <summary>
/// Tests that <see cref="BitFasterCacheService"/> does not keep data for keys that left the cache, and that
/// the per-key locks still protect <c>GetOrCreate</c>.
/// </summary>
public class BitFasterCacheMemoryTests
{
    private const int Capacity = 32;
    private const int KeyCount = 2000;

    // The cache may hold a few keys beyond its capacity in internal queues. What matters is that the number
    // follows the capacity and not the number of keys used.
    private const int MaxRetainedKeys = Capacity * 8;

    private static ICacheService CreateCache()
        => new BitFasterCacheService(
            Options.Create(new BitFasterCacheOptions { Capacity = Capacity }),
            NullLogger<BitFasterCacheService>.Instance);

    [Fact]
    public void Evicted_Entries_Lose_Their_Metadata()
    {
        var cache = CreateCache();

        for (var i = 0; i < KeyCount; i++)
        {
            cache.Set($"key-{i}", i);
        }

        var withMetadata = Enumerable.Range(0, KeyCount).Count(i => cache.GetMetadata($"key-{i}") is not null);
        Assert.InRange(withMetadata, 1, MaxRetainedKeys);
        Assert.All(cache.GetKeys(default), key => Assert.NotNull(cache.GetMetadata(key)));
    }

    [Fact]
    public void Missed_Keys_Are_Not_Kept_Forever()
    {
        var cache = CreateCache();

        for (var i = 0; i < KeyCount; i++)
        {
            cache.TryGet<int>($"key-{i}", out _);
        }

        var withMetadata = Enumerable.Range(0, KeyCount).Count(i => cache.GetMetadata($"key-{i}") is not null);
        Assert.InRange(withMetadata, 1, MaxRetainedKeys);
    }

    [Fact]
    public void Misses_Do_Not_Push_Out_The_Metadata_Of_Cached_Entries()
    {
        var cache = CreateCache();
        cache.Set("cached", "value", TimeSpan.FromMinutes(5));

        for (var i = 0; i < KeyCount; i++)
        {
            cache.TryGet<int>($"key-{i}", out _);
        }

        var metadata = cache.GetMetadata("cached");
        Assert.NotNull(metadata);
        Assert.NotNull(metadata.ExpiresAtUtc);
    }

    [Fact]
    public async Task GetOrCreate_Does_Not_Retain_Keys()
    {
        var cache = CreateCache();

        var keys = CreateEntries(cache);
        var asyncKeys = await CreateEntriesAsync(cache);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.InRange(keys.Concat(asyncKeys).Count(key => key.IsAlive), 0, MaxRetainedKeys);
        GC.KeepAlive(cache);
    }

    [Fact]
    public async Task GetOrCreateAsync_Calls_Factory_Once_For_Simultaneous_Requests()
    {
        var cache = CreateCache();
        var calls = 0;

        async Task<int> Factory()
        {
            await Task.Delay(50);
            return Interlocked.Increment(ref calls);
        }

        var results = await Task.WhenAll(
            Enumerable.Range(0, 50).Select(_ => Task.Run(() => cache.GetOrCreateAsync("key", Factory))));

        Assert.All(results, result => Assert.Equal(1, result));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task GetOrCreateAsync_Never_Runs_Two_Factories_For_A_Key_At_Once()
    {
        var cache = CreateCache();
        var running = 0;
        var overlaps = 0;

        async Task<int> Factory()
        {
            if (Interlocked.Increment(ref running) > 1)
            {
                Interlocked.Increment(ref overlaps);
            }

            await Task.Yield();
            Interlocked.Decrement(ref running);
            return 1;
        }

        // The entry expires at once, so every request takes the lock and the lock is created and released often.
        await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(async () =>
        {
            for (var i = 0; i < 500; i++)
            {
                await cache.GetOrCreateAsync("key", Factory, TimeSpan.Zero);
            }
        })));

        Assert.Equal(0, overlaps);
    }

    [Fact]
    public async Task Cancelled_Waiter_Leaves_The_Lock_Usable()
    {
        var cache = CreateCache();
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cts = new CancellationTokenSource();

        var first = cache.GetOrCreateAsync("key", () => release.Task, TimeSpan.Zero);
        var cancelled = cache.GetOrCreateAsync("key", () => Task.FromResult(2), ct: cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);

        var waiting = cache.GetOrCreateAsync("key", () => Task.FromResult(3));
        Assert.False(waiting.IsCompleted);
        release.SetResult(1);

        Assert.Equal(1, await first);
        Assert.Equal(3, await waiting.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task Failed_Factory_Leaves_The_Lock_Usable()
    {
        var cache = CreateCache();

        Assert.Throws<InvalidOperationException>(
            () => cache.GetOrCreate<int>("key", () => throw new InvalidOperationException()));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => cache.GetOrCreateAsync<int>("key", () => throw new InvalidOperationException()));

        Assert.Equal(1, await cache.GetOrCreateAsync("key", () => Task.FromResult(1)).WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task Factory_Can_Create_Other_Entries()
    {
        var cache = CreateCache();

        var value = await cache.GetOrCreateAsync("outer", async () =>
        {
            var sum = 0;
            for (var i = 0; i < 100; i++)
            {
                sum += await cache.GetOrCreateAsync($"inner-{i}", () => Task.FromResult(1));
            }

            return sum;
        }).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(100, value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference> CreateEntries(ICacheService cache)
    {
        var keys = new List<WeakReference>(KeyCount);
        for (var i = 0; i < KeyCount; i++)
        {
            var key = $"sync-{i}";
            cache.GetOrCreate(key, () => 1);
            keys.Add(new WeakReference(key));
        }

        return keys;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<List<WeakReference>> CreateEntriesAsync(ICacheService cache)
    {
        var keys = new List<WeakReference>(KeyCount);
        for (var i = 0; i < KeyCount; i++)
        {
            var key = $"async-{i}";
            await cache.GetOrCreateAsync(key, () => Task.FromResult(1));
            keys.Add(new WeakReference(key));
        }

        return keys;
    }
}
