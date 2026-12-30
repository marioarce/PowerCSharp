using System.Diagnostics;
using BitFaster.Caching.Lru;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Abstractions;

namespace PowerCSharp.Feature.Cache.BitFaster;

/// <summary>
/// <see cref="ICacheService"/> backed by BitFaster's <see cref="ConcurrentLru{TKey,TValue}"/>.
/// The BitFaster dependency is isolated to this package.
/// Entries set with a time-to-live expire that long after they were written. Expiry is checked when an
/// entry is read, so an expired entry can occupy capacity until it is next read or evicted.
/// Metadata of a cached entry is dropped with the entry. Metadata of missed keys is kept only for the most
/// recent ones, up to the same capacity.
/// </summary>
public sealed class BitFasterCacheService : ICacheService
{
    private const string ProviderName = "BitFaster";
    private const string CacheType = "Memory";
    
    private readonly ConcurrentLru<string, CacheItem> _cache;
    private readonly ConcurrentLru<string, InMemoryCacheEntryMetadata> _missMetadata;
    private readonly Dictionary<string, KeyLock> _keyLocks = new();

    /// <summary>Creates the cache with capacity from <see cref="BitFasterCacheOptions"/>.</summary>
    public BitFasterCacheService(IOptions<BitFasterCacheOptions> options, ILogger<BitFasterCacheService> logger)
    {
        var capacity = Math.Max(1, options.Value.Capacity);
        _cache = new ConcurrentLru<string, CacheItem>(capacity);
        _missMetadata = new ConcurrentLru<string, InMemoryCacheEntryMetadata>(capacity);

        logger.LogInformation(
            "BitFaster in-memory cache initialized (capacity={Capacity}). This constructor running does not " +
            "by itself confirm this instance is the one injected as ICacheService — see the Cache feature's " +
            "'Cache feature resolved' diagnostic line for the actually-bound implementation.",
            capacity);
    }

    /// <inheritdoc />
    public bool TryGet<T>(string key, out T value, CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        
        try
        {
            return Lookup(key, out value, out _) == LookupStatus.Hit;
        }
        finally
        {
            stopwatch.Stop();
        }
    }

    /// <inheritdoc />
    public T? Get<T>(string key, CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        
        try
        {
            if (TryGet<T>(key, out var value, ct))
            {
                return value;
            }
            return default;
        }
        finally
        {
            stopwatch.Stop();
        }
    }

    /// <inheritdoc />
    public Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
    {
        return RunInline(() => Get<T>(key, ct), ct);
    }

    /// <inheritdoc />
    public CacheResult<T> GetWithResult<T>(string key, CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        
        try
        {
            var status = Lookup<T>(key, out var value, out var metadata);
            if (status == LookupStatus.Hit)
            {
                return CacheResult<T>.Success(value, metadata, ProviderName, CacheType, stopwatch.Elapsed);
            }

            if (status == LookupStatus.Expired)
            {
                return CacheResult<T>.Expired(metadata, ProviderName, CacheType, stopwatch.Elapsed);
            }

            return CacheResult<T>.NotFound(key, ProviderName, CacheType, stopwatch.Elapsed);
        }
        finally
        {
            stopwatch.Stop();
        }
    }

    /// <inheritdoc />
    public Task<CacheResult<T>> GetWithResultAsync<T>(string key, CancellationToken ct = default)
    {
        return RunInline(() => GetWithResult<T>(key, ct), ct);
    }

    /// <inheritdoc />
    public void Set<T>(string key, T value, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        // ConcurrentLru evicts by recency/capacity only, so the expiry is stored with the value.
        var now = DateTime.UtcNow;
        DateTime? expiresAtUtc = ttl.HasValue ? now.Add(ttl.Value) : null;
        var metadata = new InMemoryCacheEntryMetadata(
            key: key,
            createdAtUtc: now,
            lastAccessedUtc: now,
            expiresAtUtc: expiresAtUtc,
            sizeBytes: null, // Not tracked for in-memory cache
            isFresh: true,
            accessCount: 1,
            hitCount: 0,
            missCount: 0);

        _cache.AddOrUpdate(key, new CacheItem(value, metadata));
        _missMetadata.TryRemove(key);
    }

    /// <inheritdoc />
    public Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        return RunInline(() => Set(key, value, ttl, ct), ct);
    }

    /// <inheritdoc />
    public void Remove(string key, CancellationToken ct = default)
    {
        _cache.TryRemove(key);
        _missMetadata.TryRemove(key);
    }

    /// <inheritdoc />
    public Task RemoveAsync(string key, CancellationToken ct = default)
    {
        return RunInline(() => Remove(key, ct), ct);
    }

    /// <inheritdoc />
    public void Clear(CancellationToken ct = default)
    {
        _cache.Clear();
        _missMetadata.Clear();
    }

    /// <inheritdoc />
    public Task ClearAsync(CancellationToken ct = default)
    {
        return RunInline(() => Clear(ct), ct);
    }

    /// <inheritdoc />
    public IReadOnlyCollection<string> GetKeys(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        return _cache.Where(entry => !entry.Value.IsExpired(now)).Select(entry => entry.Key).ToArray();
    }

    /// <inheritdoc />
    public Task<IReadOnlyCollection<string>> GetKeysAsync(CancellationToken ct = default)
    {
        return RunInline(() => GetKeys(ct), ct);
    }

    /// <inheritdoc />
    public CacheEntryMetadata? GetMetadata(string key, CancellationToken ct = default)
    {
        if (_cache.TryGet(key, out var item))
        {
            return item.Metadata;
        }

        return _missMetadata.TryGet(key, out var metadata) ? metadata : null;
    }

    /// <inheritdoc />
    public Task<CacheEntryMetadata?> GetMetadataAsync(string key, CancellationToken ct = default)
    {
        return RunInline(() => GetMetadata(key, ct), ct);
    }

    /// <inheritdoc />
    public T GetOrCreate<T>(string key, Func<T> factory, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        if (TryGet<T>(key, out var existing, ct))
        {
            return existing;
        }

        var keyLock = RentKeyLock(key);
        try
        {
            keyLock.Semaphore.Wait(ct);
            try
            {
                if (TryGet<T>(key, out existing, ct))
                {
                    return existing;
                }

                var created = factory();
                Set(key, created, ttl, ct);
                return created;
            }
            finally
            {
                keyLock.Semaphore.Release();
            }
        }
        finally
        {
            ReturnKeyLock(key, keyLock);
        }
    }

    /// <inheritdoc />
    public async Task<T> GetOrCreateAsync<T>(string key, Func<Task<T>> factory, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        if (TryGet<T>(key, out var existing, ct))
        {
            return existing;
        }

        var keyLock = RentKeyLock(key);
        try
        {
            await keyLock.Semaphore.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (TryGet<T>(key, out existing, ct))
                {
                    return existing;
                }

                var created = await factory().ConfigureAwait(false);
                Set(key, created, ttl, ct);
                return created;
            }
            finally
            {
                keyLock.Semaphore.Release();
            }
        }
        finally
        {
            ReturnKeyLock(key, keyLock);
        }
    }

    /// <summary>
    /// Runs an in-memory call on the calling thread and returns a completed task. Cancellation and exceptions
    /// are reported through the task.
    /// </summary>
    private static Task<TResult> RunInline<TResult>(Func<TResult> call, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return Task.FromCanceled<TResult>(ct);
        }

        try
        {
            return Task.FromResult(call());
        }
        catch (Exception exception)
        {
            return Task.FromException<TResult>(exception);
        }
    }

    /// <inheritdoc cref="RunInline{TResult}(Func{TResult}, CancellationToken)"/>
    private static Task RunInline(Action call, CancellationToken ct)
    {
        return RunInline(
            () =>
            {
                call();
                return true;
            },
            ct);
    }

    /// <summary>
    /// Gets the lock for a key and counts the caller as a user of it. Each call needs one
    /// <see cref="ReturnKeyLock"/>. The lock is removed only when its last user returns it, so all
    /// simultaneous callers for a key share the same one.
    /// </summary>
    private KeyLock RentKeyLock(string key)
    {
        lock (_keyLocks)
        {
            if (!_keyLocks.TryGetValue(key, out var keyLock))
            {
                keyLock = new KeyLock();
                _keyLocks.Add(key, keyLock);
            }

            keyLock.Users++;
            return keyLock;
        }
    }

    private void ReturnKeyLock(string key, KeyLock keyLock)
    {
        lock (_keyLocks)
        {
            keyLock.Users--;
            if (keyLock.Users == 0)
            {
                _keyLocks.Remove(key);
            }
        }
    }

    private LookupStatus Lookup<T>(string key, out T value, out InMemoryCacheEntryMetadata metadata)
    {
        value = default!;

        if (!_cache.TryGet(key, out var item))
        {
            metadata = RecordMiss(key);
            return LookupStatus.NotFound;
        }

        metadata = item.Metadata;

        if (item.IsExpired(DateTime.UtcNow))
        {
            // Remove only this item: another thread may already have stored a new value for the key.
            _cache.TryRemove(new KeyValuePair<string, CacheItem>(key, item));
            metadata.UpdateAccess(isHit: false);
            _missMetadata.AddOrUpdate(key, metadata);
            return LookupStatus.Expired;
        }

        if (item.Value is T typed)
        {
            metadata.UpdateAccess(isHit: true);
            value = typed;
            return LookupStatus.Hit;
        }

        metadata.UpdateAccess(isHit: false);
        return LookupStatus.NotFound;
    }

    private InMemoryCacheEntryMetadata RecordMiss(string key)
    {
        if (_missMetadata.TryGet(key, out var metadata))
        {
            metadata.UpdateAccess(isHit: false);
            return metadata;
        }

        var now = DateTime.UtcNow;
        metadata = new InMemoryCacheEntryMetadata(
            key: key,
            createdAtUtc: now,
            lastAccessedUtc: now,
            expiresAtUtc: null,
            sizeBytes: null,
            isFresh: false,
            accessCount: 1,
            hitCount: 0,
            missCount: 1);
        _missMetadata.AddOrUpdate(key, metadata);
        return metadata;
    }

    private enum LookupStatus
    {
        NotFound,
        Expired,
        Hit
    }

    /// <summary>A cached value with its metadata. Compared by reference, so each write is distinct.</summary>
    private sealed class CacheItem
    {
        public CacheItem(object? value, InMemoryCacheEntryMetadata metadata)
        {
            Value = value;
            Metadata = metadata;
        }

        public object? Value { get; }

        public InMemoryCacheEntryMetadata Metadata { get; }

        public bool IsExpired(DateTime utcNow) => Metadata.ExpiresAtUtc.HasValue && utcNow >= Metadata.ExpiresAtUtc.Value;
    }

    /// <summary>The lock for one key, with the number of callers that hold it or wait for it.</summary>
    private sealed class KeyLock
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);

        public int Users { get; set; }
    }
}
