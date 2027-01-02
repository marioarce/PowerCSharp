using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PowerCSharp.Extensions.Objects;
using PowerCSharp.Feature.Cache.Abstractions;
using PowerCSharp.Helpers;

namespace PowerCSharp.Feature.Cache.Disk;

/// <summary>
/// Disk-backed LRU cache implementation with atomic writes, locking per key, and background cleanup.
/// With <see cref="DiskCacheFeatureOptions.EnableCrossProcessLocking"/> on, processes on the same machine can share
/// one directory. Targets net8.0.
/// </summary>
public sealed class DiskCacheService : IDiskCacheService, IDisposable
{
    private const string ProviderName = "DiskCache";
    private const string CacheType = "Disk";

    // Mutex prefix for cross-process synchronization
    private const string StoreMutexPrefix = "Global\\PowerCSharp_DiskCache_";

    // Performance and validation thresholds
    private const int LargeCacheThreshold = 100_000;
    private const int MinimumCleanupIntervalSeconds = 60;
    private const int MaximumDefaultTtlSeconds = 86400; // 24 hours

    // File and path constants
    private const string DefaultCacheDirectoryName = "powercsharp-disk-cache";
    private const string IndexFileName = "index.json";
    private const string TestAccessFileName = ".cache_access_test";

    // Validation character sets
    private static readonly char[] ProblematicPathCharacters = { '<', '>', '"', '|', '*', '?' };

    // Semaphore and concurrency constants
    private const int SemaphoreMaxConcurrency = 1;

    private static readonly TimeSpan AbandonedTempFileAge = TimeSpan.FromHours(1);
    
    private readonly DiskCacheFeatureOptions _options;
    private readonly ILogger<DiskCacheService> _logger;
    private readonly string _rootDirectory;
    private readonly string _indexPath;

    // Guards the index, the index file and the mutex. Never await while holding it.
    private readonly object _storeLock = new();
    private readonly Mutex? _storeMutex;
    private int _storeDepth;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _keyLocks = new();

    private DiskCacheIndex _index = new();
    private System.Threading.Timer? _cleanupTimer;
    private bool _disposed;

    /// <summary>Creates the disk cache, ensuring the storage directory exists.</summary>
    public DiskCacheService(IOptions<DiskCacheFeatureOptions> options, ILogger<DiskCacheService> logger)
    {
        ValidateOptions(options.Value);
        
        _options = options.Value;
        _logger = logger;

        // Log warnings for potentially problematic configurations
        if (_options.MaxEntries > LargeCacheThreshold)
        {
            _logger.LogWarning(
                "MaxEntries is set to {MaxEntries:N0}, which may impact performance. " +
                "Consider using a smaller value for better memory usage.",
                _options.MaxEntries);
        }

        if (_options.CleanupIntervalSeconds < MinimumCleanupIntervalSeconds && _options.EnableBackgroundCleanup)
        {
            _logger.LogWarning(
                "CleanupIntervalSeconds is set to {CleanupIntervalSeconds} seconds, " +
                "which may impact performance. Consider using a larger interval ({MinimumCleanupIntervalSeconds}+ seconds).",
                _options.CleanupIntervalSeconds,
                MinimumCleanupIntervalSeconds);
        }

        if (_options.DefaultTtlSeconds > MaximumDefaultTtlSeconds) // More than 24 hours
        {
            _logger.LogWarning(
                "DefaultTtlSeconds is set to {DefaultTtlSeconds:N0} seconds ({Days:F1} days), " +
                "which may result in stale cache entries. Consider using a shorter TTL.",
                _options.DefaultTtlSeconds,
                TimeSpan.FromSeconds(_options.DefaultTtlSeconds).TotalDays);
        }

        _rootDirectory = _options.DirectoryPath
            ?? Path.Combine(Path.GetTempPath(), DefaultCacheDirectoryName);

        Directory.CreateDirectory(_rootDirectory);

        _indexPath = Path.Combine(_rootDirectory, IndexFileName);

        // The mutex must exist before the first read of the index
        if (_options.EnableCrossProcessLocking)
        {
            _storeMutex = CreateStoreMutex(_rootDirectory);
        }

        InStore(() =>
        {
            LoadIndex();
            DeleteAbandonedTempFiles();
            return true;
        });

        if (_options.EnableBackgroundCleanup)
        {
            StartCleanupTimer();
        }

        _logger.LogInformation("Disk cache initialized at {Directory}", _rootDirectory);
    }

    /// <summary>
    /// Validates the disk cache options and throws descriptive exceptions for invalid configurations.
    /// </summary>
    /// <param name="options">The options to validate.</param>
    /// <exception cref="ArgumentException">Thrown when an option has an invalid value.</exception>
    /// <exception cref="DirectoryNotFoundException">Thrown when the specified directory path is invalid.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when the specified directory is not accessible.</exception>
    private static void ValidateOptions(DiskCacheFeatureOptions options)
    {
        // Validate DirectoryPath if specified
        if (!string.IsNullOrEmpty(options.DirectoryPath))
        {
            // Check for invalid path characters
            var invalidChars = Path.GetInvalidPathChars();

            if (options.DirectoryPath.IndexOfAny(invalidChars) >= 0)
            {
                var foundInvalidChars = options
                    .DirectoryPath
                    .Where(c => invalidChars.Contains(c))
                    .Distinct();

                throw new ArgumentException(
                    $"DirectoryPath contains invalid characters: '{options.DirectoryPath}'. " +
                    $"Invalid characters found: {string.Join(", ", foundInvalidChars.Select(c => $"'{c}'"))}",
                    nameof(options.DirectoryPath));
            }

            // Additional validation for common problematic characters that might not be in GetInvalidPathChars
            if (options.DirectoryPath.IndexOfAny(ProblematicPathCharacters) >= 0)
            {
                var foundProblematicChars = options
                    .DirectoryPath
                    .Where(c => ProblematicPathCharacters.Contains(c))
                    .Distinct();

                throw new ArgumentException(
                    $"DirectoryPath contains problematic characters: '{options.DirectoryPath}'. " +
                    $"Problematic characters found: {string.Join(", ", foundProblematicChars.Select(c => $"'{c}'"))}",
                    nameof(options.DirectoryPath));
            }

            // Check if the path is absolute or relative
            var fullPath = Path.GetFullPath(options.DirectoryPath);
            
            // Try to create the directory to validate accessibility
            try
            {
                Directory.CreateDirectory(fullPath);
                
                // Test write access by creating a temporary file
                var testFile = Path.Combine(fullPath, $"{TestAccessFileName}_{Guid.NewGuid():N}");

                try
                {
                    File.WriteAllText(testFile, "test");
                    File.Delete(testFile);
                }
                catch (UnauthorizedAccessException)
                {
                    throw new UnauthorizedAccessException(
                        $"Directory '{fullPath}' is not writable. " +
                        "Ensure the application has write permissions to the specified directory.");
                }
                catch (IOException ex)
                {
                    throw new IOException(
                        $"Directory '{fullPath}' is not accessible for writing. " +
                        "The path may be on a read-only filesystem or network drive.", ex);
                }
            }
            catch (DirectoryNotFoundException)
            {
                throw new DirectoryNotFoundException(
                    $"Directory path '{options.DirectoryPath}' (resolved to '{fullPath}') does not exist " +
                    "and cannot be created. Ensure the parent directory exists and is accessible.");
            }
            catch (PathTooLongException)
            {
                throw new ArgumentException(
                    $"Directory path '{options.DirectoryPath}' is too long. " +
                    "The path exceeds the maximum allowed length.",
                    nameof(options.DirectoryPath));
            }
        }

        // Validate DefaultTtlSeconds
        if (options.DefaultTtlSeconds < 0)
        {
            throw new ArgumentException(
                $"DefaultTtlSeconds must be non-negative. Value provided: {options.DefaultTtlSeconds}. " +
                "Use 0 for no expiry, or a positive number of seconds for TTL.",
                nameof(options.DefaultTtlSeconds));
        }

        // Validate MaxEntries
        if (options.MaxEntries <= 0)
        {
            throw new ArgumentException(
                $"MaxEntries must be positive. Value provided: {options.MaxEntries}. " +
                "The cache must be able to store at least one entry.",
                nameof(options.MaxEntries));
        }

        // Validate CleanupIntervalSeconds when background cleanup is enabled
        if (options.EnableBackgroundCleanup && options.CleanupIntervalSeconds <= 0)
        {
            throw new ArgumentException(
                $"CleanupIntervalSeconds must be positive when EnableBackgroundCleanup is true. " +
                $"Value provided: {options.CleanupIntervalSeconds}. " +
                "The cleanup interval must be at least 1 second.",
                nameof(options.CleanupIntervalSeconds));
        }
    }

    /// <summary>
    /// Starts the background cleanup timer for all TFMs.
    /// </summary>
    private void StartCleanupTimer()
    {
        var interval = TimeSpan.FromSeconds(_options.CleanupIntervalSeconds);

        _cleanupTimer = new System.Threading.Timer(
            _ => RunBackgroundCleanup(),
            null,
            interval,
            interval);

        _logger.LogDebug("Background cleanup timer started with interval {Interval}s", _options.CleanupIntervalSeconds);
    }

    private void RunBackgroundCleanup()
    {
        try
        {
            PurgeExpired();
        }
        catch (Exception ex)
        {
            // An exception that leaves a timer callback stops the process
            _logger.LogError(ex, "Background cleanup of the disk cache failed");
        }
    }

    /// <summary>
    /// Creates the mutex that all processes with the same cache directory share.
    /// </summary>
    private static Mutex CreateStoreMutex(string directory)
    {
        // string.GetHashCode() is different in every process, so the name uses SHA-256.
        // Upper case gives one name on file systems that ignore case.
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)).ToUpperInvariant();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)));

        return new Mutex(false, StoreMutexPrefix + hash);
    }

    /// <summary>
    /// Runs an action that reads or changes the index or the cache files. With cross-process locking on, it also takes
    /// the shared mutex and loads the changes of the other processes first.
    /// The action must be synchronous, because a mutex belongs to the thread that took it.
    /// </summary>
    private T InStore<T>(Func<T> action)
    {
        lock (_storeLock)
        {
            // An inner call already has the mutex and the current index
            if (_storeMutex == null || _storeDepth > 0)
            {
                return action();
            }

            try
            {
                _storeMutex.WaitOne();
            }
            catch (AbandonedMutexException)
            {
                // The mutex is ours now. Files are moved into place, so none of them is half written.
                _logger.LogWarning("Another process stopped while it was using the disk cache at {Directory}", _rootDirectory);
            }

            _storeDepth++;

            try
            {
                ReloadIndex();

                return action();
            }
            finally
            {
                _storeDepth--;
                _storeMutex.ReleaseMutex();
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        var keyLock = _keyLocks.GetOrAdd(key, _ => new SemaphoreSlim(SemaphoreMaxConcurrency, SemaphoreMaxConcurrency));

        await keyLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            using var read = OpenEntry(key);

            if (read.Stream == null)
            {
                return default;
            }

            return await JsonSerializer
                .DeserializeAsync<T>(read.Stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            keyLock.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask SetAsync<T>(string key, T value, CancellationToken cancellationToken = default)
    {
        var keyLock = _keyLocks.GetOrAdd(key, _ => new SemaphoreSlim(SemaphoreMaxConcurrency, SemaphoreMaxConcurrency));

        await keyLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await SetCoreAsync(key, value, HashFileName(key), ttl: null, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            keyLock.Release();
        }
    }

    /// <inheritdoc />
    public ValueTask<T?> GetAsync<T>(string key, CacheFileKind fileKind, CancellationToken cancellationToken = default)
    {
        // The index entry already has the file name, which includes the file kind
        return GetAsync<T>(key, cancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask SetAsync<T>(string key, T value, CacheFileKind fileKind, CancellationToken cancellationToken = default)
    {
        var keyLock = _keyLocks.GetOrAdd(key, _ => new SemaphoreSlim(SemaphoreMaxConcurrency, SemaphoreMaxConcurrency));

        await keyLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await SetCoreAsync(key, value, HashFileName(key, fileKind), ttl: null, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            keyLock.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask<CacheResult<T>> GetWithResultAsync<T>(string key, CancellationToken ct = default)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var keyLock = _keyLocks.GetOrAdd(key, _ => new SemaphoreSlim(SemaphoreMaxConcurrency, SemaphoreMaxConcurrency));

        await keyLock.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            using var read = OpenEntry(key);

            if (read.Status == ReadStatus.NotFound)
            {
                return CacheResult<T>.NotFound(key, ProviderName, CacheType, stopwatch.Elapsed);
            }

            if (read.Status == ReadStatus.Expired)
            {
                return CacheResult<T>.Expired(read.Metadata!, ProviderName, CacheType, stopwatch.Elapsed);
            }

            if (read.Stream == null)
            {
                return CacheResult<T>.Error(key, ProviderName, CacheType, stopwatch.Elapsed);
            }

            var value = await JsonSerializer
                .DeserializeAsync<T>(read.Stream, cancellationToken: ct)
                .ConfigureAwait(false);

            return value != null
                ? CacheResult<T>.Success(value, read.Metadata!, ProviderName, CacheType, stopwatch.Elapsed)
                : CacheResult<T>.Error(key, ProviderName, CacheType, stopwatch.Elapsed);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to read cache file for key {Key}", key);

            return CacheResult<T>.Error(key, ProviderName, CacheType, stopwatch.Elapsed);
        }
        finally
        {
            keyLock.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask<CacheResult<T>> GetWithMetadataAsync<T>(string key, CacheFileKind fileKind, CancellationToken cancellationToken = default)
    {
        // For now, delegate to the standard GetWithResultAsync since file kind is already encoded in the file path
        return await GetWithResultAsync<T>(key, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<CacheEntryMetadata?> GetMetadataAsync(string key, CancellationToken cancellationToken = default)
    {
        var keyLock = _keyLocks.GetOrAdd(key, _ => new SemaphoreSlim(SemaphoreMaxConcurrency, SemaphoreMaxConcurrency));

        await keyLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return InStore(() =>
            {
                if (!_index.Entries.TryGetValue(key, out var entry))
                {
                    return null;
                }

                var filePath = Path.Combine(_rootDirectory, entry.FilePath);
                var file = new FileInfo(filePath);

                return CreateMetadata(key, entry, file.Exists ? file.Length : null, filePath, isFresh: false);
            });
        }
        finally
        {
            keyLock.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask<CacheEntryMetadata?> GetMetadataAsync(string key, CacheFileKind fileKind, CancellationToken cancellationToken = default)
    {
        // For now, delegate to the standard GetMetadataAsync since file kind is already encoded in the file path
        return await GetMetadataAsync(key, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public T? Get<T>(string key, CancellationToken ct = default)
    {
        return AsyncHelper.RunSync(() =>
            GetAsync<T>(key, ct)
        );
    }

    /// <inheritdoc />
    public T? Get<T>(string key, CacheFileKind fileKind, CancellationToken ct = default)
    {
        return AsyncHelper.RunSync(() =>
            GetAsync<T>(key, fileKind, ct)
        );
    }

    /// <inheritdoc />
    public void Set<T>(string key, T value, CancellationToken ct = default)
    {
        AsyncHelper.RunSync(() =>
            SetAsync(key, value, ct)
        );
    }

    /// <inheritdoc />
    public void Set<T>(string key, T value, CacheFileKind fileKind, CancellationToken ct = default)
    {
        AsyncHelper.RunSync(() =>
            SetAsync(key, value, fileKind, ct)
        );
    }

    /// <inheritdoc />
    public CacheResult<T> GetWithResult<T>(string key, CancellationToken ct = default)
    {
        return AsyncHelper.RunSync(() => GetWithResultAsync<T>(key, ct));
    }

    /// <inheritdoc />
    public void Remove(string key, CancellationToken ct = default)
    {
        var keyLock = _keyLocks.GetOrAdd(key, _ => new SemaphoreSlim(SemaphoreMaxConcurrency, SemaphoreMaxConcurrency));

        keyLock.Wait(ct);

        try
        {
            RemoveAndSave(key);
        }
        finally
        {
            keyLock.Release();
        }
    }

    /// <inheritdoc />
    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        var keyLock = _keyLocks.GetOrAdd(key, _ => new SemaphoreSlim(SemaphoreMaxConcurrency, SemaphoreMaxConcurrency));

        await keyLock.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            RemoveAndSave(key);
        }
        finally
        {
            keyLock.Release();
        }
    }

    /// <inheritdoc />
    public void Clear(CancellationToken ct = default)
    {
        InStore(() =>
        {
            foreach (var key in _index.Entries.Keys.ToList())
            {
                RemoveEntry(key);
            }

            SaveIndex();
            return true;
        });
    }

    /// <inheritdoc />
    public async Task ClearAsync(CancellationToken ct = default)
    {
        await Task.Run(() => Clear(ct), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public IReadOnlyCollection<string> GetKeys(CancellationToken ct = default)
    {
        return InStore(() => _index.Entries.Keys.ToArray());
    }

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<string>> GetKeysAsync(CancellationToken ct = default)
    {
        return await Task.Run(() => GetKeys(ct), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public CacheEntryMetadata? GetMetadata(string key, CancellationToken ct = default)
    {
        return AsyncHelper.RunSync(() => 
        {
            var valueTask = GetMetadataAsync(key, ct);
            return valueTask.AsTask();
        });
    }

    /// <inheritdoc />
    async Task<CacheEntryMetadata?> ICacheStore.GetMetadataAsync(string key, CancellationToken ct)
    {
        return await GetMetadataAsync(key, ct)
            .AsTask()
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public ValueTask<CacheResult<T>> GetWithResultAsync<T>(string key, CacheFileKind fileKind, CancellationToken ct = default)
    {
        // The index entry already has the file name, which includes the file kind
        return GetWithResultAsync<T>(key, ct);
    }

    /// <inheritdoc />
    public ValueTask<T> GetOrCreateAsync<T>(string key, Func<Task<T>> factory, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        return GetOrCreateCoreAsync(key, HashFileName(key), factory, ttl, ct);
    }

    /// <inheritdoc />
    public ValueTask<T> GetOrCreateAsync<T>(string key, CacheFileKind fileKind, Func<Task<T>> factory, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        return GetOrCreateCoreAsync(key, HashFileName(key, fileKind), factory, ttl, ct);
    }

    /// <inheritdoc />
    public T GetOrCreate<T>(string key, Func<T> factory, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        return AsyncHelper.RunSync(() => GetOrCreateAsync(key, () => Task.Run(factory, ct), ttl, ct));
    }

    /// <summary>
    /// Creates metadata from a cache index entry.
    /// </summary>
    private DiskCacheEntryMetadata CreateMetadata(string key, DiskCacheIndexEntry entry, long? sizeBytes = null, string? filePath = null, bool isFresh = false)
    {
        // Try to determine file kind from file extension
        CacheFileKind? fileKind = null;

        if (filePath != null)
        {
            var extension = Path.GetExtension(filePath);
            var allKinds = CacheFileKind.All;
            fileKind = allKinds.FirstOrDefault(k => k.MatchesExtension(extension));
        }

        return new DiskCacheEntryMetadata(
            key: key,
            fileKind: fileKind,
            createdAtUtc: entry.CreatedAtUtc,
            lastAccessedUtc: entry.LastAccessedUtc,
            expiresAtUtc: entry.ExpiresAtUtc,
            sizeBytes: sizeBytes,
            filePath: filePath,
            isFresh: isFresh);
    }

    /// <summary>
    /// Purges expired entries from the cache. Synchronous primitive that can be called manually
    /// or by the background timer.
    /// </summary>
    public void PurgeExpired()
    {
        InStore(() =>
        {
            var expiredKeys = _index.Entries
                .Where(kvp => IsExpired(kvp.Value))
                .Select(kvp => kvp.Key)
                .ToList();

            foreach (var key in expiredKeys)
            {
                RemoveEntry(key);
            }

            if (expiredKeys.Count > 0)
            {
                SaveIndex();
                _logger.LogInformation("Purged {Count} expired entries", expiredKeys.Count);
            }

            return true;
        });
    }

    /// <summary>
    /// Evicts least-recently-used entries to stay within the MaxEntries limit.
    /// </summary>
    public void EvictToLimit()
    {
        InStore(() =>
        {
            var evicted = EvictIfNeeded();

            if (evicted > 0)
            {
                SaveIndex();
                _logger.LogInformation("Evicted {Count} LRU entries", evicted);
            }

            return true;
        });
    }

    /// <summary>
    /// Asynchronously purges expired entries from the cache.
    /// </summary>
    public async ValueTask PurgeExpiredAsync(CancellationToken cancellationToken = default)
    {
        await Task.Run(() => PurgeExpired(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Asynchronously evicts least-recently-used entries to stay within the MaxEntries limit.
    /// </summary>
    public async ValueTask EvictToLimitAsync(CancellationToken cancellationToken = default)
    {
        await Task.Run(() => EvictToLimit(), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<T> GetOrCreateCoreAsync<T>(string key, string fileName, Func<Task<T>> factory, TimeSpan? ttl, CancellationToken ct)
    {
        var keyLock = _keyLocks.GetOrAdd(key, _ => new SemaphoreSlim(SemaphoreMaxConcurrency, SemaphoreMaxConcurrency));

        await keyLock.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            using (var read = TryOpenEntry(key))
            {
                if (read?.Stream != null)
                {
                    var value = await JsonSerializer
                        .DeserializeAsync<T>(read.Stream, cancellationToken: ct)
                        .ConfigureAwait(false);

                    return value!;
                }
            }

            var created = await factory().ConfigureAwait(false);

            try
            {
                // SetAsync would wait for the lock that this method holds
                await SetCoreAsync(key, created, fileName, ttl, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The caller asked for the value, and the factory created it
                _logger.LogError(ex, "Failed to save the created value for key {Key}, returning it without caching", key);
            }

            return created;
        }
        finally
        {
            keyLock.Release();
        }
    }

    /// <summary>
    /// Opens an entry for GetOrCreate. Returns null if the store cannot be used, for example because the disk is full and
    /// the last access cannot be saved, so that the factory creates the value.
    /// </summary>
    private EntryRead? TryOpenEntry(string key)
    {
        try
        {
            return OpenEntry(key);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Failed to read the entry for key {Key}, creating the value again", key);
            return null;
        }
    }

    /// <summary>
    /// Finds an entry, updates its last access and opens its file. The caller must hold the in-process lock of the key.
    /// An expired entry, or one without a file, is removed.
    /// </summary>
    private EntryRead OpenEntry(string key)
    {
        return InStore(() =>
        {
            if (!_index.Entries.TryGetValue(key, out var entry))
            {
                return new EntryRead(ReadStatus.NotFound);
            }

            if (IsExpired(entry))
            {
                var expired = CreateMetadata(key, entry, isFresh: false);
                RemoveAndSave(key);

                return new EntryRead(ReadStatus.Expired, expired);
            }

            var filePath = Path.Combine(_rootDirectory, entry.FilePath);

            if (!File.Exists(filePath))
            {
                _logger.LogWarning("Cache file missing for key {Key}, removing from index", key);
                RemoveAndSave(key);

                return new EntryRead(ReadStatus.FileMissing);
            }

            entry.LastAccessedUtc = DateTime.UtcNow;
            SaveIndex();

            var stream = OpenFile(filePath);

            return new EntryRead(
                ReadStatus.Found,
                CreateMetadata(key, entry, stream.Length, filePath, isFresh: true),
                stream);
        });
    }

    private Stream OpenFile(string filePath)
    {
        // Another process can replace the file after the mutex is released, so read all of it now
        if (_storeMutex != null)
        {
            return new MemoryStream(File.ReadAllBytes(filePath), writable: false);
        }

        // The lock of the key prevents a new write while the file is open. Delete is shared for eviction and Clear.
        return new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
    }

    /// <summary>
    /// Writes a value and its index entry. The caller must hold the in-process lock of the key.
    /// </summary>
    private async Task SetCoreAsync<T>(string key, T value, string fileName, TimeSpan? ttl, CancellationToken cancellationToken)
    {
        var filePath = Path.Combine(_rootDirectory, fileName);

        // Atomic write: temp file then move. The name is unique, so that two writers never share a temp file.
        var tempPath = CreateTempPath(filePath);

        try
        {
            using (var stream = File.Create(tempPath))
            {
                await JsonSerializer
                    .SerializeAsync(stream, value, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
            }

            InStore(() =>
            {
                File.Move(tempPath, filePath, overwrite: true);

                // A value saved before with another file kind has another file name
                if (_index.Entries.TryGetValue(key, out var previous) && previous.FilePath != fileName)
                {
                    File.Delete(Path.Combine(_rootDirectory, previous.FilePath));
                }

                var now = DateTime.UtcNow;

                _index.Entries[key] = new DiskCacheIndexEntry
                {
                    FilePath = fileName,
                    CreatedAtUtc = now,
                    LastAccessedUtc = now,
                    ExpiresAtUtc = GetExpiration(now, ttl)
                };

                EvictIfNeeded();
                SaveIndex();
                return true;
            });
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
    }

    private static string CreateTempPath(string filePath) => $"{filePath}.{Guid.NewGuid():N}.tmp";

    private void TryDeleteTempFile(string tempPath)
    {
        try
        {
            File.Delete(tempPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Failed to delete temporary cache file {Path}", tempPath);
        }
    }

    /// <summary>
    /// Returns when an entry expires: after <paramref name="ttl"/> if it is set, otherwise after the default TTL.
    /// Returns null for an entry that never expires.
    /// </summary>
    private DateTime? GetExpiration(DateTime now, TimeSpan? ttl)
    {
        if (ttl == null)
        {
            return _options.DefaultTtlSeconds > 0 ? now.AddSeconds(_options.DefaultTtlSeconds) : null;
        }

        if (ttl.Value <= TimeSpan.Zero)
        {
            return now;
        }

        return ttl.Value < DateTime.MaxValue - now ? now + ttl.Value : null;
    }

    private void RemoveAndSave(string key)
    {
        InStore(() =>
        {
            if (RemoveEntry(key))
            {
                SaveIndex();
            }

            return true;
        });
    }

    /// <summary>Removes an entry and its file. Call it inside <see cref="InStore{T}"/>, and save the index after it.</summary>
    private bool RemoveEntry(string key)
    {
        if (!_index.Entries.TryGetValue(key, out var entry))
        {
            return false;
        }

        File.Delete(Path.Combine(_rootDirectory, entry.FilePath));

        return _index.Entries.Remove(key);
    }

    /// <summary>Removes the least recently used entries above the limit. Call it inside <see cref="InStore{T}"/>.</summary>
    private int EvictIfNeeded()
    {
        var excess = _index.Entries.Count - _options.MaxEntries;

        if (excess <= 0)
        {
            return 0;
        }

        var toEvict = _index.Entries
            .OrderBy(kvp => kvp.Value.LastAccessedUtc)
            .Take(excess)
            .Select(kvp => kvp.Key)
            .ToList();

        foreach (var key in toEvict)
        {
            RemoveEntry(key);
        }

        return toEvict.Count;
    }

    private bool IsExpired(DiskCacheIndexEntry? entry)
    {
        if (entry == null)
        {
            return false;
        }

        return entry.ExpiresAtUtc.HasValue && DateTime.UtcNow >= entry.ExpiresAtUtc.Value;
    }

    private string HashFileName(string key)
    {
        var hash = key.ComputeHash();

        return hash + ".json";
    }

    private string HashFileName(string key, CacheFileKind fileKind)
    {
        var hash = key.ComputeHash();

        return hash + fileKind.Extension;
    }

    /// <summary>Loads the index at startup. An index that cannot be read starts empty.</summary>
    private void LoadIndex()
    {
        try
        {
            _index = ReadIndexFile();
            _logger.LogInformation("Loaded index with {Count} entries", _index.Entries.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load index, starting fresh");
            _index = new DiskCacheIndex();
        }
    }

    /// <summary>
    /// Loads the changes of the other processes. An I/O error reaches the caller, because going on with an empty index
    /// would remove the entries of all processes at the next save.
    /// </summary>
    private void ReloadIndex()
    {
        try
        {
            _index = ReadIndexFile();
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "The disk cache index is not valid, starting fresh");
            _index = new DiskCacheIndex();
        }
    }

    private DiskCacheIndex ReadIndexFile()
    {
        return File.Exists(_indexPath)
            ? JsonSerializer.Deserialize<DiskCacheIndex>(File.ReadAllText(_indexPath)) ?? new DiskCacheIndex()
            : new DiskCacheIndex();
    }

    private void SaveIndex()
    {
        // Atomic write: temp file then move
        var tempPath = CreateTempPath(_indexPath);

        try
        {
            File.WriteAllText(tempPath, JsonSerializer.Serialize(_index));
            File.Move(tempPath, _indexPath, overwrite: true);
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
    }

    /// <summary>Deletes temp files that a stopped process left behind. Recent files can belong to a write in progress.</summary>
    private void DeleteAbandonedTempFiles()
    {
        var limit = DateTime.UtcNow - AbandonedTempFileAge;

        foreach (var file in new DirectoryInfo(_rootDirectory).EnumerateFiles("*.tmp"))
        {
            // Only names from CreateTempPath: <file name>.<guid>.tmp
            var parts = file.Name.Split('.');

            if (parts.Length >= 4 && Guid.TryParseExact(parts[^2], "N", out _) && file.LastWriteTimeUtc < limit)
            {
                TryDeleteTempFile(file.FullName);
            }
        }
    }

    /// <summary>
    /// Releases the resources used by the disk cache service, including the cleanup timer
    /// and the cross-process mutex.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _cleanupTimer?.Dispose();

        // Wait for an operation that is using the mutex
        lock (_storeLock)
        {
            _storeMutex?.Dispose();
        }

        foreach (var keyLock in _keyLocks.Values)
        {
            keyLock.Dispose();
        }

        _keyLocks.Clear();
    }

    private enum ReadStatus
    {
        NotFound,
        Expired,
        FileMissing,
        Found,
    }

    /// <summary>The result of looking up an entry. <see cref="Stream"/> is set only when the entry was found.</summary>
    private sealed record EntryRead(ReadStatus Status, DiskCacheEntryMetadata? Metadata = null, Stream? Stream = null) : IDisposable
    {
        public void Dispose() => Stream?.Dispose();
    }
}
