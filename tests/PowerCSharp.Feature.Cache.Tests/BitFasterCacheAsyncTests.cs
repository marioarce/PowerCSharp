using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Abstractions;
using PowerCSharp.Feature.Cache.BitFaster;

namespace PowerCSharp.Feature.Cache.Tests;

/// <summary>
/// Tests that the async methods of <see cref="BitFasterCacheService"/> that wrap an in-memory call complete
/// on the calling thread, and still report cancellation and exceptions through the task.
/// </summary>
public class BitFasterCacheAsyncTests
{
    [ThreadStatic]
    private static string? _threadValue;

    private static readonly Dictionary<string, Func<ICacheService, string, CancellationToken, Task>> Calls = new()
    {
        ["GetAsync"] = (cache, key, ct) => cache.GetAsync<string>(key, ct),
        ["GetWithResultAsync"] = (cache, key, ct) => cache.GetWithResultAsync<string>(key, ct),
        ["SetAsync"] = (cache, key, ct) => cache.SetAsync(key, "new", ct: ct),
        ["RemoveAsync"] = (cache, key, ct) => cache.RemoveAsync(key, ct),
        ["ClearAsync"] = (cache, _, ct) => cache.ClearAsync(ct),
        ["GetKeysAsync"] = (cache, _, ct) => cache.GetKeysAsync(ct),
        ["GetMetadataAsync"] = (cache, key, ct) => cache.GetMetadataAsync(key, ct)
    };

    public static IEnumerable<object[]> AllCalls => Calls.Keys.Select(call => new object[] { call });

    public static IEnumerable<object[]> CallsWithKey
        => Calls.Keys.Except(new[] { "ClearAsync", "GetKeysAsync" }).Select(call => new object[] { call });

    private static ICacheService CreateCache()
        => new BitFasterCacheService(
            Options.Create(new BitFasterCacheOptions()),
            NullLogger<BitFasterCacheService>.Instance);

    [Theory]
    [MemberData(nameof(AllCalls))]
    public void Continuation_Runs_On_The_Calling_Thread(string call)
    {
        var cache = CreateCache();
        string? valueAfterAwait = null;
        var threadAfterAwait = 0;

        async Task CallAndRecord()
        {
            await Calls[call](cache, "key", CancellationToken.None).ConfigureAwait(false);
            valueAfterAwait = _threadValue;
            threadAfterAwait = Environment.CurrentManagedThreadId;
        }

        // A dedicated thread, so no thread pool thread can hold the value or resume the call by chance.
        Exception? failure = null;
        var callingThread = new Thread(() =>
        {
            try
            {
                _threadValue = "set by the caller";
                CallAndRecord().GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        callingThread.Start();
        callingThread.Join();

        Assert.Null(failure);
        Assert.Equal("set by the caller", valueAfterAwait);
        Assert.Equal(callingThread.ManagedThreadId, threadAfterAwait);
    }

    [Theory]
    [MemberData(nameof(AllCalls))]
    public async Task Cancelled_Token_Gives_A_Cancelled_Task_And_Leaves_The_Cache_Alone(string call)
    {
        var cache = CreateCache();
        cache.Set("key", "old");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var task = Calls[call](cache, "key", cts.Token);

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.True(task.IsCanceled);
        Assert.Equal(cts.Token, exception.CancellationToken);
        Assert.Equal("old", cache.Get<string>("key"));
    }

    [Theory]
    [MemberData(nameof(CallsWithKey))]
    public async Task Exception_Arrives_Through_The_Task(string call)
    {
        var cache = CreateCache();

        var task = Calls[call](cache, null!, CancellationToken.None);

        Assert.True(task.IsFaulted);
        await Assert.ThrowsAsync<ArgumentNullException>(() => task);
    }

    [Fact]
    public async Task Async_Calls_Return_The_Same_Results_As_The_Synchronous_Ones()
    {
        var cache = CreateCache();

        await cache.SetAsync("key", "value", TimeSpan.FromMinutes(5));
        Assert.Equal("value", await cache.GetAsync<string>("key"));
        Assert.True((await cache.GetWithResultAsync<string>("key")).IsSuccess);
        Assert.Equal(new[] { "key" }, await cache.GetKeysAsync());
        Assert.NotNull((await cache.GetMetadataAsync("key"))?.ExpiresAtUtc);

        await cache.RemoveAsync("key");
        Assert.Null(await cache.GetAsync<string>("key"));

        await cache.SetAsync("other", "value");
        await cache.ClearAsync();
        Assert.Empty(await cache.GetKeysAsync());
    }
}
