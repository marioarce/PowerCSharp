# PowerCSharp.Feature.Cache — API Reference

> The Cache pluggable feature family: framework-agnostic contracts, the feature module, and two provider implementations. Each package in the family versions independently under `PowerCSharpFeatureCacheVersion`.

---

## Package Family Overview

| Package | Role | Target Frameworks | Version |
|---|---|---|---|
| `PowerCSharp.Feature.Cache.Abstractions` | Contracts + NoOp floor | `netstandard2.0` + `net8.0` | `$(PowerCSharpFeatureCacheVersion)` |
| `PowerCSharp.Feature.Cache` | Module + options + ASP.NET Core wiring | `net8.0` | `$(PowerCSharpFeatureCacheVersion)` |
| `PowerCSharp.Feature.Cache.BitFaster` | BitFaster in-memory LRU provider | `netstandard2.0` + `net8.0` | `$(PowerCSharpFeatureCacheVersion)` |
| `PowerCSharp.Feature.Cache.Disk` | Disk-backed LRU provider | `net8.0` | `$(PowerCSharpFeatureCacheVersion)` |

### Dependency direction

```
PowerCSharp.Feature.Cache.Abstractions         contracts + NoOp, no third-party deps
   ├─ PowerCSharp.Feature.Cache                module + options, also uses Features.Abstractions
   ├─ PowerCSharp.Feature.Cache.BitFaster      isolates BitFaster.Caching
   └─ PowerCSharp.Feature.Cache.Disk           also uses Features.Abstractions, Core, Helpers and Extensions
```

Each package references the one above it, not its neighbors. The disk provider has no third-party dependency of its own, but it gets `System.Linq.Dynamic.Core` and `Ben.Demystifier` through `PowerCSharp.Extensions`.

---

## 1. PowerCSharp.Feature.Cache.Abstractions

### Core interfaces

#### `ICacheStore`

Management operations shared by both cache contracts:

```csharp
public interface ICacheStore
{
    void Remove(string key, CancellationToken ct = default);
    Task RemoveAsync(string key, CancellationToken ct = default);
    void Clear(CancellationToken ct = default);
    Task ClearAsync(CancellationToken ct = default);
    IReadOnlyCollection<string> GetKeys(CancellationToken ct = default);
    Task<IReadOnlyCollection<string>> GetKeysAsync(CancellationToken ct = default);
    CacheEntryMetadata? GetMetadata(string key, CancellationToken ct = default);
    Task<CacheEntryMetadata?> GetMetadataAsync(string key, CancellationToken ct = default);
}
```

#### `ICacheService`

In-memory cache. `Get` and `GetAsync` return the value, or `default` on a miss. Use `GetWithResult` or `GetWithResultAsync` to tell a miss from a stored `default` value.

```csharp
public interface ICacheService : ICacheStore
{
    bool TryGet<T>(string key, out T value, CancellationToken ct = default);
    T? Get<T>(string key, CancellationToken ct = default);
    Task<T?> GetAsync<T>(string key, CancellationToken ct = default);
    CacheResult<T> GetWithResult<T>(string key, CancellationToken ct = default);
    Task<CacheResult<T>> GetWithResultAsync<T>(string key, CancellationToken ct = default);
    void Set<T>(string key, T value, TimeSpan? ttl = null, CancellationToken ct = default);
    Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken ct = default);
    T GetOrCreate<T>(string key, Func<T> factory, TimeSpan? ttl = null, CancellationToken ct = default);
    Task<T> GetOrCreateAsync<T>(string key, Func<Task<T>> factory, TimeSpan? ttl = null, CancellationToken ct = default);
}
```

#### `IDiskCacheService`

Disk cache. It extends `ICacheStore`, not `ICacheService`, so the two are registered and resolved separately.

```csharp
public interface IDiskCacheService : ICacheStore
{
    ValueTask<T?> GetAsync<T>(string key, CancellationToken ct = default);
    ValueTask<T?> GetAsync<T>(string key, CacheFileKind fileKind, CancellationToken ct = default);
    T? Get<T>(string key, CancellationToken ct = default);
    T? Get<T>(string key, CacheFileKind fileKind, CancellationToken ct = default);
    ValueTask SetAsync<T>(string key, T value, CancellationToken ct = default);
    ValueTask SetAsync<T>(string key, T value, CacheFileKind fileKind, CancellationToken ct = default);
    void Set<T>(string key, T value, CancellationToken ct = default);
    void Set<T>(string key, T value, CacheFileKind fileKind, CancellationToken ct = default);
    ValueTask<CacheResult<T>> GetWithResultAsync<T>(string key, CancellationToken ct = default);
    ValueTask<CacheResult<T>> GetWithResultAsync<T>(string key, CacheFileKind fileKind, CancellationToken ct = default);
    CacheResult<T> GetWithResult<T>(string key, CancellationToken ct = default);
    ValueTask<CacheEntryMetadata?> GetMetadataAsync(string key, CacheFileKind fileKind, CancellationToken ct = default);
    ValueTask<T> GetOrCreateAsync<T>(string key, Func<Task<T>> factory, TimeSpan? ttl = null, CancellationToken ct = default);
    ValueTask<T> GetOrCreateAsync<T>(string key, CacheFileKind fileKind, Func<Task<T>> factory, TimeSpan? ttl = null, CancellationToken ct = default);
    T GetOrCreate<T>(string key, Func<T> factory, TimeSpan? ttl = null, CancellationToken ct = default);
}
```

### Value types

#### `CacheResult<T>`

```csharp
public sealed class CacheResult<T>
{
    public T? Value { get; }
    public bool IsSuccess { get; }
    public bool IsNotFound { get; }
    public bool IsExpired { get; }
    public CacheResultReason Reason { get; }      // Success, NotFound, Expired, Error
    public CacheEntryMetadata? Metadata { get; }

    public DateTime RetrievedAtUtc { get; }
    public string? ProviderName { get; }
    public string? CacheType { get; }
    public TimeSpan RetrievalDuration { get; }
    public TimeSpan TotalCacheTime { get; }
    public long HitCount { get; }
    public long MissCount { get; }
    public double HitRatio { get; }

    public T? GetValueOrDefault(T? defaultValue = default);
    public T GetValueOrThrow();
    public void Deconstruct(out bool isSuccess, out T? value);
}
```

Providers create results with the static methods `Success`, `NotFound`, `Expired` and `Error`.

#### `CacheEntryMetadata`

Abstract base class. `InMemoryCacheEntryMetadata` adds `IsEvictable`, `Priority` and `MemoryPressureScore`. `DiskCacheEntryMetadata` adds `FileKind` and `FilePath`.

```csharp
public abstract class CacheEntryMetadata
{
    public string Key { get; }
    public DateTime CreatedAtUtc { get; }
    public DateTime LastAccessedUtc { get; }
    public DateTime? ExpiresAtUtc { get; }
    public long? SizeBytes { get; }
    public bool IsFresh { get; }
    public long AccessCount { get; }
    public long HitCount { get; }
    public long MissCount { get; }

    public bool IsExpired { get; }
    public TimeSpan? TimeToExpire { get; }
    public TimeSpan Age { get; }
    public TimeSpan TimeSinceLastAccess { get; }
}
```

#### `CacheFileKind` (disk-specific)

A class with a registry, not an enum. Each kind has an `Id`, `Name`, `Extension` and `Description`.

| Id | Extension |
|---|---|
| `json` | `.json` |
| `binary` | `.bin` |
| `compressed` | `.gz` |
| `metadata` | `.meta` |
| `temp` | `.tmp` |

Read them with `CacheFileKind.All` or `CacheFileKind.GetById("json")`. Add your own with `CacheFileKind.Register(id, name, extension, description)`.

#### `CacheProvider` enum

```csharp
public enum CacheProvider
{
    None = 0,
    BitFaster = 1,
    Memory = 2      // future
}
```

The enum names the backends but does not select one. The provider package you register does.

### NoOp implementations

| Class | Interface | Behaviour |
|---|---|---|
| `NoOpCacheService` | `ICacheService` | All reads return miss; writes are no-ops. Safe-off floor when no provider is active. |
| `NoOpDiskCacheService` | `IDiskCacheService` | All reads return miss; writes are no-ops. Safe-off floor when the disk provider is not registered. |

---

## 2. PowerCSharp.Feature.Cache

### `CacheFeatureModule`

`IFeatureModule` implementation. Auto-discoverable (parameterless constructor). Always registered via `ConfigureServices` (Model A — module self-gates).

```csharp
public const string Key = "Cache";   // FeatureKey
public int Order => 100;
```

`ConfigureServices` behaviour:
1. Binds `CacheFeatureOptions` from `PowerFeatures:Cache` config section.
2. Registers `NoOpCacheService` and `NoOpDiskCacheService` via `TryAddSingleton` (safe-off floor).
3. Logs an info message when the feature is disabled.
4. Provider packages use plain `AddSingleton` which takes precedence over the `TryAdd` NoOp.

### `CacheFeatureOptions` (inherits `FeatureOptionsBase`)

```csharp
public sealed class CacheFeatureOptions : FeatureOptionsBase
{
    public bool Enabled { get; set; }        // inherited
    public CacheProvider Provider { get; set; } = CacheProvider.None;
    public int Capacity { get; set; } = 1000;
}
```

`Provider` is bound from configuration, but no package reads it. Register a provider package to choose the backend.

### `AddCacheFeature` (explicit extension)

```csharp
IServiceCollection AddCacheFeature(
    this IServiceCollection services,
    IConfiguration configuration)
```

Explicit alternative to auto-discovery. Binds `CacheFeatureOptions` and registers the NoOp floor, without the engine scan.

### Configuration

```json
{
  "PowerFeatures": {
    "Cache": {
      "Enabled": true,
      "Capacity": 5000
    }
  }
}
```

---

## 3. PowerCSharp.Feature.Cache.BitFaster

### `BitFasterCacheService`

Implements `ICacheService` backed by BitFaster's `ConcurrentLru`. The `BitFaster.Caching` dependency is isolated to this package.

| Feature | Detail |
|---|---|
| **Target** | `netstandard2.0` + `net8.0` |
| **Eviction** | Concurrent LRU, up to `Capacity` entries |
| **Expiry** | Per entry, with the `ttl` argument. Without one, an entry stays until it is evicted |
| **Stampede protection** | `GetOrCreate` / `GetOrCreateAsync` use one lock per key, so the factory runs once |
| **Metadata** | Access, hit and miss counts, created/expires timestamps |
| **Thread safety** | Thread-safe |

### Registration

```csharp
services.AddCacheBitFaster(configuration);
```

The host makes this call. It binds `BitFasterCacheOptions` from `PowerFeatures:Cache` and registers `BitFasterCacheService` with a plain `AddSingleton`, which takes precedence over the NoOp `TryAdd`. `CacheFeatureModule` does not register a provider for you.

---

## 4. PowerCSharp.Feature.Cache.Disk

### `DiskCacheService`

Implements `IDiskCacheService` with a local-disk LRU store.

| Feature | Detail |
|---|---|
| **Target** | `net8.0` |
| **Storage** | One JSON file per entry under `DirectoryPath`, plus one `index.json` |
| **Eviction** | LRU eviction when `MaxEntries` is exceeded |
| **Expiry** | `DefaultTtlSeconds` applies to every entry, unless you pass a `ttl` to `GetOrCreate` or `GetOrCreateAsync` |
| **Writes** | Write to a temporary file, then rename |
| **Write errors** | `Set` and `SetAsync` throw. `GetOrCreate` and `GetOrCreateAsync` log the error and return the value |
| **Locking** | Per key, inside one process. Turn on `EnableCrossProcessLocking` (off by default) in every process that shares a directory on the same machine. It does not cover network shares or separate containers |
| **Background cleanup** | A timer removes expired entries every `CleanupIntervalSeconds` |
| **Manual cleanup** | `PurgeExpired()` and `EvictToLimit()` on `DiskCacheService` |

### `DiskCacheFeatureOptions` (inherits `FeatureOptionsBase`)

```csharp
public sealed class DiskCacheFeatureOptions : FeatureOptionsBase
{
    public string? DirectoryPath { get; set; }              // default: <temp>/powercsharp-disk-cache
    public int DefaultTtlSeconds { get; set; }              // 0 = no expiry
    public int MaxEntries { get; set; } = 10000;
    public bool EnableBackgroundCleanup { get; set; } = true;
    public int CleanupIntervalSeconds { get; set; } = 300;
    public bool EnableCrossProcessLocking { get; set; } = false;
}
```

### Registration

```csharp
services.AddCacheDisk(configuration);
```

### Configuration

```json
{
  "PowerFeatures": {
    "DiskCache": {
      "DirectoryPath": "/var/cache/myapp",
      "DefaultTtlSeconds": 7200,
      "MaxEntries": 5000,
      "CleanupIntervalSeconds": 1800
    }
  }
}
```

### File layout

```
<DirectoryPath>/
  index.json           keys, timestamps and file names
  <key-hash>.json      serialized value
```

An entry written with a `CacheFileKind` uses the extension of that kind instead of `.json`.

---

## 5. What Turns the Cache On

| | No provider package | Provider package referenced, not registered | Provider registered |
|---|---|---|---|
| **Result** | NoOp, no third-party dependency | NoOp | Provider active |

`AddCacheBitFaster()` and `AddCacheDisk()` register the provider whenever they are called. They do not read `PowerFeatures:Cache:Enabled` or `PowerFeatures:DiskCache:Enabled`. To turn the cache on or off in configuration, check the flag in the host:

```csharp
if (builder.Configuration.GetValue<bool>("PowerFeatures:Cache:Enabled"))
{
    builder.Services.AddCacheBitFaster(builder.Configuration);
}
```

---

## 6. Host Integration — Full Example

```csharp
// Program.cs

// Option A: auto-discovery via engine scan
builder.Services.AddPowerFeatures(builder.Configuration, options =>
{
    options.ScanAssemblies(typeof(CacheFeatureModule).Assembly);
});

// Option B: explicit registration (no reflection)
builder.Services.AddCacheFeature(builder.Configuration);

// Either way, register a provider. Without one, the NoOp default stays active.
builder.Services.AddCacheBitFaster(builder.Configuration);

var app = builder.Build();
app.UsePowerFeatures();
```

```csharp
// In a service/controller
public class MyService(ICacheService cache)
{
    public async Task<MyData> GetDataAsync(string key)
    {
        var result = await cache.GetWithResultAsync<MyData>(key);
        if (result.IsSuccess)
            return result.Value!;

        var data = await FetchFromSourceAsync(key);
        await cache.SetAsync(key, data, TimeSpan.FromMinutes(10));
        return data;
    }
}
```

---

## 7. Related Documents

- [`PowerCSharp.Features.Architecture.md`](PowerCSharp.Features.Architecture.md) — Two-tier design, dependency topology
- [`PowerCSharp.Features.Authoring-Guide.md`](PowerCSharp.Features.Authoring-Guide.md) — Cache family as the canonical worked example
- [`PowerCSharp.Feature.Cache.Disk.Plan.md`](PowerCSharp.Feature.Cache.Disk.Plan.md) — Disk cache design notes and implementation history
- [`PowerCSharp.Features.md`](PowerCSharp.Features.md) — Features engine API reference
