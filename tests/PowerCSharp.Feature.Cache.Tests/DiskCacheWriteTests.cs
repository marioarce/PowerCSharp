using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Abstractions;
using PowerCSharp.Feature.Cache.Disk;

namespace PowerCSharp.Feature.Cache.Tests;

public sealed class DiskCacheWriteTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"disk-cache-write-{Guid.NewGuid():N}");

    private DiskCacheService CreateCache(int defaultTtlSeconds = 0, int maxEntries = 1000)
        => new(
            Options.Create(new DiskCacheFeatureOptions
            {
                DirectoryPath = _directory,
                DefaultTtlSeconds = defaultTtlSeconds,
                MaxEntries = maxEntries,
                EnableBackgroundCleanup = false,
            }),
            NullLogger<DiskCacheService>.Instance);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task SetAsync_LargeValues_AreReadableWhenItCompletes()
    {
        using var cache = CreateCache();
        var value = Enumerable.Range(0, 200_000).ToArray();

        for (var i = 0; i < 10; i++)
        {
            await cache.SetAsync($"key-{i}", value);

            var stored = await cache.GetAsync<int[]>($"key-{i}");

            Assert.NotNull(stored);
            Assert.Equal(value.Length, stored.Length);
        }
    }

    [Fact]
    public async Task SetAsync_WithFileKind_LargeValue_IsReadableWhenItCompletes()
    {
        using var cache = CreateCache();
        var value = Enumerable.Range(0, 200_000).ToArray();

        await cache.SetAsync("key", value, CacheFileKind.GetById("json")!);

        Assert.NotNull(await cache.GetAsync<int[]>("key", CacheFileKind.GetById("json")!));
    }

    [Fact]
    public async Task SetAsync_WriteFails_ErrorReachesCallerAndNoTempFileStays()
    {
        using var cache = CreateCache();

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await cache.SetAsync("key", new ThrowingValue()).AsTask().WaitAsync(TimeSpan.FromSeconds(10)));

        Assert.Null(await cache.GetAsync<string>("key"));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public async Task SetAsync_WriteFails_PreviousValueStays()
    {
        using var cache = CreateCache();
        await cache.SetAsync("key", "first");

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await cache.SetAsync("key", new ThrowingValue()));

        Assert.Equal("first", await cache.GetAsync<string>("key"));
    }

    [Fact]
    public async Task GetOrCreateAsync_MissingKey_CreatesStoresAndReturns()
    {
        using var cache = CreateCache();
        var calls = 0;

        Task<string> Factory()
        {
            calls++;
            return Task.FromResult("created");
        }

        var first = await cache.GetOrCreateAsync("key", Factory).AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        var second = await cache.GetOrCreateAsync("key", Factory).AsTask().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("created", first);
        Assert.Equal("created", second);
        Assert.Equal(1, calls);
        Assert.Equal("created", await cache.GetAsync<string>("key"));
    }

    [Fact]
    public async Task GetOrCreateAsync_WithFileKind_MissingKey_CreatesStoresAndReturns()
    {
        using var cache = CreateCache();

        var value = await cache
            .GetOrCreateAsync("key", CacheFileKind.GetById("json")!, () => Task.FromResult("created"))
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("created", value);
        Assert.Equal("created", await cache.GetAsync<string>("key", CacheFileKind.GetById("json")!));
    }

    [Fact]
    public async Task GetOrCreate_MissingKey_CreatesStoresAndReturns()
    {
        using var cache = CreateCache();

        var value = await Task
            .Run(() => cache.GetOrCreate("key", () => "created"))
            .WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("created", value);
        Assert.Equal("created", cache.Get<string>("key"));
    }

    [Fact]
    public async Task GetOrCreateAsync_ValueCannotBeWritten_ReturnsTheValue()
    {
        using var cache = CreateCache();
        var value = new ThrowingValue();

        Assert.Same(value, await cache.GetOrCreateAsync("key", () => Task.FromResult(value)));
        Assert.Same(value, cache.GetOrCreate("key", () => value));
        Assert.Empty(cache.GetKeys());
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("stored")]
    [InlineData("expired")]
    public async Task GetOrCreateAsync_IndexCannotBeSaved_ReturnsTheValue(string key)
    {
        using var cache = CreateCache();
        await cache.SetAsync("stored", "value");
        await cache.GetOrCreateAsync("expired", () => Task.FromResult("old"), TimeSpan.Zero);
        BlockIndexFile();

        Assert.Equal("value", await cache.GetOrCreateAsync(key, () => Task.FromResult("value")));
        await Assert.ThrowsAnyAsync<Exception>(async () => await cache.SetAsync(key, "value"));
    }

    [Fact]
    public async Task GetOrCreateAsync_FactoryFails_ErrorReachesCaller()
    {
        using var cache = CreateCache();

        await Assert.ThrowsAsync<IOException>(
            async () => await cache.GetOrCreateAsync<string>("key", () => throw new IOException("factory")));
    }

    [Fact]
    public async Task GetOrCreateAsync_CanceledDuringWrite_Throws()
    {
        using var cache = CreateCache();
        using var source = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await cache.GetOrCreateAsync(
            "key",
            () =>
            {
                source.Cancel();
                return Task.FromResult("created");
            },
            ct: source.Token));
    }

    [Fact]
    public async Task GetOrCreateAsync_ConcurrentCallers_RunFactoryOnce()
    {
        using var cache = CreateCache();
        var calls = 0;

        var tasks = Enumerable.Range(0, 20).Select(_ => cache.GetOrCreateAsync("key", async () =>
        {
            Interlocked.Increment(ref calls);
            await Task.Delay(50);
            return "created";
        }).AsTask());

        var values = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.All(values, v => Assert.Equal("created", v));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task GetOrCreateAsync_Ttl_OverridesDefault()
    {
        using var cache = CreateCache(defaultTtlSeconds: 3600);

        await cache
            .GetOrCreateAsync("short", () => Task.FromResult("v"), TimeSpan.FromMinutes(5))
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(10));
        await cache
            .GetOrCreateAsync("default", () => Task.FromResult("v"))
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(10));
        await cache
            .GetOrCreateAsync("forever", () => Task.FromResult("v"), TimeSpan.MaxValue)
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(TimeSpan.FromMinutes(5), await GetTtlAsync(cache, "short"));
        Assert.Equal(TimeSpan.FromHours(1), await GetTtlAsync(cache, "default"));
        Assert.Null(await GetTtlAsync(cache, "forever"));
    }

    [Fact]
    public async Task Remove_IsSaved_AfterRestart()
    {
        using (var cache = CreateCache())
        {
            await cache.SetAsync("key", "value");
            await cache.RemoveAsync("key");
        }

        using var restarted = CreateCache();

        Assert.Empty(restarted.GetKeys());
    }

    [Fact]
    public async Task SetAsync_OtherFileKind_RemovesThePreviousFile()
    {
        using var cache = CreateCache();

        await cache.SetAsync("key", "first", CacheFileKind.GetById("binary")!);
        await cache.SetAsync("key", "second", CacheFileKind.GetById("json")!);

        Assert.Equal("second", await cache.GetAsync<string>("key"));
        Assert.Empty(Directory.GetFiles(_directory, "*.bin"));
    }

    [Fact]
    public void Startup_DeletesOnlyOldTempFilesOfTheCache()
    {
        Directory.CreateDirectory(_directory);
        var old = Path.Combine(_directory, $"abc.json.{Guid.NewGuid():N}.tmp");
        var recent = Path.Combine(_directory, $"abc.json.{Guid.NewGuid():N}.tmp");
        var other = Path.Combine(_directory, "other.tmp");

        foreach (var file in new[] { old, recent, other })
        {
            File.WriteAllText(file, "{}");
        }

        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddHours(-2));
        File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddHours(-2));

        using var cache = CreateCache();

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
        Assert.True(File.Exists(other));
    }

    /// <summary>A directory in place of index.json makes every save of the index fail, on all platforms.</summary>
    private void BlockIndexFile()
    {
        var path = Path.Combine(_directory, "index.json");
        File.Delete(path);
        Directory.CreateDirectory(path);
    }

    private static async Task<TimeSpan?> GetTtlAsync(DiskCacheService cache, string key)
    {
        var metadata = await cache.GetMetadataAsync(key);
        Assert.NotNull(metadata);

        return metadata.ExpiresAtUtc - metadata.CreatedAtUtc;
    }

    private sealed class ThrowingValue
    {
        public string Name => throw new InvalidOperationException("The value cannot be written.");
    }
}
