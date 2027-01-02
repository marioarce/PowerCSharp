using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Disk;

namespace PowerCSharp.Feature.Cache.Tests;

/// <summary>Starts real processes that share one cache directory.</summary>
public sealed class DiskCacheMultiProcessTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"disk-cache-processes-{Guid.NewGuid():N}");

    private DiskCacheService CreateCache(int maxEntries = 1000)
        => new(
            Options.Create(new DiskCacheFeatureOptions
            {
                DirectoryPath = _directory,
                MaxEntries = maxEntries,
                EnableCrossProcessLocking = true,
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
    public async Task SharedDirectory_KeepsTheEntriesOfAllProcesses()
    {
        const int entries = 40;
        string[] prefixes = { "a", "b", "c" };

        // This instance is open before the workers write
        using var cache = CreateCache();
        await cache.SetAsync("own", "own-value");

        await Task.WhenAll(prefixes.Select(p => RunWorkerAsync(p, entries)));

        foreach (var prefix in prefixes)
        {
            for (var i = 0; i < entries; i++)
            {
                Assert.Equal($"{prefix}-value-{i}", await cache.GetAsync<string>($"{prefix}-{i}"));
            }
        }

        Assert.Equal("own-value", await cache.GetAsync<string>("own"));
        Assert.EndsWith($"-value-{entries - 1}", await cache.GetAsync<string>("shared"));
        Assert.Equal((prefixes.Length * entries) + 2, cache.GetKeys().Count);
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public async Task SharedDirectory_RemoveAndClear_ReachTheOtherInstance()
    {
        using var first = CreateCache();
        using var second = CreateCache();

        await first.SetAsync("one", 1);
        await first.SetAsync("two", 2);
        Assert.Equal(1, await second.GetAsync<int>("one"));

        await second.RemoveAsync("one");
        Assert.Equal(new[] { "two" }, first.GetKeys());

        second.Clear();
        Assert.Empty(first.GetKeys());
    }

    [Fact]
    public async Task ConcurrentWritesWithEviction_DoNotBlock()
    {
        using var cache = CreateCache(maxEntries: 3);

        var writes = Enumerable.Range(0, 8).Select(worker => Task.Run(async () =>
        {
            for (var i = 0; i < 50; i++)
            {
                await cache.SetAsync($"key-{(worker + i) % 10}", i);
            }
        }));

        await Task.WhenAll(writes).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.True(cache.GetKeys().Count <= 3);
    }

    private async Task RunWorkerAsync(string prefix, int entries)
    {
        var worker = Path.Combine(AppContext.BaseDirectory, "PowerCSharp.Feature.Cache.Disk.TestWorker.dll");
        var start = new ProcessStartInfo("dotnet") { RedirectStandardError = true };

        foreach (var argument in new[] { worker, _directory, prefix, entries.ToString() })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var error = process.StandardError.ReadToEndAsync();

        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"Worker '{prefix}' did not finish.");
        }

        Assert.True(process.ExitCode == 0, await error);
    }
}
