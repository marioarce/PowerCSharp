using System.Collections.Concurrent;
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
/// </summary>
public sealed class BitFasterCacheService : ICacheService
{
    private const string ProviderName = "BitFaster";
    private const string CacheType = "Memory";
    
    private readonly ConcurrentLru<string, CacheItem> _cache;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _keyLocks = new();
    private readonly ConcurrentDictionary<string, InMemoryCacheEntryMetadata> _metadata = new();

    /// <summary>Creates the cache with capacity from <see cref="BitFasterCacheOptions"/>.</summary>
    public BitFasterCacheService(IOptions<BitFasterCacheOptions> options, ILogger<BitFasterCacheService> logger)
    {
        var capacity = Math.Max(1, options.Value.Capacity);
        _cache = new ConcurrentLru<string, CacheItem>(capacity);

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
            return Lookup(key, out value) == LookupStatus.Hit;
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
    public async Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
    {
        return await Task.Run(() => Get<T>(key, ct), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public CacheResult<T> GetWithResult<T>(string key, CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        
        try
        {
            var status = Lookup<T>(key, out var value);
            if (status == LookupStatus.Hit)
            {
                var metadata = GetMetadata(key, ct);
                return CacheResult<T>.Success(value, metadata, ProviderName, CacheType, stopwatch.Elapsed);
            }

            if (status == LookupStatus.Expired && GetMetadata(key, ct) is { } expiredMetadata)
            {
                return CacheResult<T>.Expired(expiredMetadata, ProviderName, CacheType, stopwatch.Elapsed);
            }

            return CacheResult<T>.NotFound(key, ProviderName, CacheType, stopwatch.Elapsed);
        }
        finally
        {
            stopwatch.Stop();
        }
    }

    /// <inheritdoc />
    public async Task<CacheResult<T>> GetWithResultAsync<T>(string key, CancellationToken ct = default)
    {
        return await Task.Run(() => GetWithResult<T>(key, ct), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Set<T>(string key, T value, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        // ConcurrentLru evicts by recency/capacity only, so the expiry is stored with the value.
        var now = DateTime.UtcNow;
        DateTime? expiresAtUtc = ttl.HasValue ? now.Add(ttl.Value) : null;
        _cache.AddOrUpdate(key, new CacheItem(value, expiresAtUtc));

        // Create or update metadata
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
        
        _metadata.AddOrUpdate(key, metadata, (_, _) => metadata);
    }

    /// <inheritdoc />
    public async Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        await Task.Run(() => Set(key, value, ttl, ct), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Remove(string key, CancellationToken ct = default)
    {
        _cache.TryRemove(key);
        _metadata.TryRemove(key, out _);
    }

    /// <inheritdoc />
    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        await Task.Run(() => Remove(key, ct), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Clear(CancellationToken ct = default)
    {
        _cache.Clear();
        _metadata.Clear();
    }

    /// <inheritdoc />
    public async Task ClearAsync(CancellationToken ct = default)
    {
        await Task.Run(() => Clear(ct), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public IReadOnlyCollection<string> GetKeys(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        return _cache.Where(entry => !entry.Value.IsExpired(now)).Select(entry => entry.Key).ToArray();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<string>> GetKeysAsync(CancellationToken ct = default)
    {
        return await Task.Run(() => GetKeys(ct), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public CacheEntryMetadata? GetMetadata(string key, CancellationToken ct = default)
    {
        return _metadata.TryGetValue(key, out var metadata) ? metadata : null;
    }

    /// <inheritdoc />
    public async Task<CacheEntryMetadata?> GetMetadataAsync(string key, CancellationToken ct = default)
    {
        return await Task.Run(() => GetMetadata(key, ct), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public T GetOrCreate<T>(string key, Func<T> factory, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        if (TryGet<T>(key, out var existing, ct))
        {
            return existing;
        }

        var keyLock = _keyLocks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        keyLock.Wait(ct);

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
            keyLock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<T> GetOrCreateAsync<T>(string key, Func<Task<T>> factory, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        if (TryGet<T>(key, out var existing, ct))
        {
            return existing;
        }

        var keyLock = _keyLocks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await keyLock.WaitAsync(ct).ConfigureAwait(false);
        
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
            keyLock.Release();
        }
    }

    private LookupStatus Lookup<T>(string key, out T value)
    {
        var status = LookupStatus.NotFound;

        if (_cache.TryGet(key, out var item))
        {
            if (item.IsExpired(DateTime.UtcNow))
            {
                // Remove only this item: another thread may already have stored a new value for the key.
                _cache.TryRemove(new KeyValuePair<string, CacheItem>(key, item));
                status = LookupStatus.Expired;
            }
            else if (item.Value is T typed)
            {
                UpdateMetadataForHit(key);
                value = typed;
                return LookupStatus.Hit;
            }
        }

        UpdateMetadataForMiss(key);
        value = default!;
        return status;
    }

    private void UpdateMetadataForHit(string key)
    {
        if (_metadata.TryGetValue(key, out var metadata))
        {
            metadata.UpdateAccess(isHit: true);
        }
        else
        {
            // Create metadata for existing entry without creation time
            var now = DateTime.UtcNow;
            metadata = new InMemoryCacheEntryMetadata(
                key: key,
                createdAtUtc: now,
                lastAccessedUtc: now,
                expiresAtUtc: null,
                sizeBytes: null,
                isFresh: true,
                accessCount: 1,
                hitCount: 1,
                missCount: 0);
            _metadata.TryAdd(key, metadata);
        }
    }

    private void UpdateMetadataForMiss(string key)
    {
        if (_metadata.TryGetValue(key, out var metadata))
        {
            metadata.UpdateAccess(isHit: false);
        }
        else
        {
            // Create metadata for miss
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
            _metadata.TryAdd(key, metadata);
        }
    }

    private enum LookupStatus
    {
        NotFound,
        Expired,
        Hit
    }

    /// <summary>A cached value with its expiry. Compared by reference, so each write is distinct.</summary>
    private sealed class CacheItem
    {
        private readonly DateTime? _expiresAtUtc;

        public CacheItem(object? value, DateTime? expiresAtUtc)
        {
            Value = value;
            _expiresAtUtc = expiresAtUtc;
        }

        public object? Value { get; }

        public bool IsExpired(DateTime utcNow) => _expiresAtUtc.HasValue && utcNow >= _expiresAtUtc.Value;
    }
}
