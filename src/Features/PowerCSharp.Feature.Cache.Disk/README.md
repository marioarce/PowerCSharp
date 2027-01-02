# PowerCSharp.Feature.Cache.Disk

![PowerCSharp Banner](https://raw.githubusercontent.com/marioarce/PowerCSharp/0191ee12092c28ccf5a578e59977583117a3ff00/docs/images/PowerCSharp_Banner.png)

Disk-backed LRU cache implementation for the PowerCSharp Cache feature.

- Targets `net8.0`, so it runs on **.NET 8.0 and later**.
- Atomic writes (temp file + `File.Move`) so readers never see partial files.
- LRU eviction with configurable count cap and TTL expiry.
- Background cleanup via portable timer (all TFMs) + `IHostedService` on net8.0 for graceful shutdown.
- Single JSON index file for fast lookups.
- Locking per key, inside one process.
- `EnableCrossProcessLocking` lets processes on the same machine share a cache directory. It is off by default.

## Usage

```csharp
services.AddCacheDisk(configuration);
```

Configuration section:

```json
{
  "PowerFeatures": {
    "DiskCache": {
      "DirectoryPath": "/path/to/cache",
      "DefaultTtlSeconds": 3600,
      "MaxEntries": 10000,
      "EnableBackgroundCleanup": true,
      "CleanupIntervalSeconds": 300,
      "EnableCrossProcessLocking": false
    }
  }
}
```

## Sharing a directory between processes

Set `EnableCrossProcessLocking` to `true` in every process that uses the directory, and give all of them the same `DirectoryPath`. Each process then sees the entries of the others.

- It works between processes on the same machine. It does not work over a network share, or between containers that only share a volume.
- Every operation waits for one lock on the directory and reads the index file again, so it is slower. Keep it off when one process uses the directory.
- `GetOrCreate` runs the factory once per process. Two processes that miss the same key at the same time can both run it, and the last value stays.

## Manual control

```csharp
var disk = serviceProvider.GetRequiredService<IDiskCacheService>();
await disk.SetAsync("key", value);
var result = await disk.GetAsync<MyType>("key");
```

For manual eviction/expiry:

```csharp
var cache = (DiskCacheService)disk;
cache.PurgeExpired();
cache.EvictToLimit();
```

## Details

- **Package ID:** `PowerCSharp.Feature.Cache.Disk`
- **Depends on:** `PowerCSharp.Feature.Cache.Abstractions` (+ `PowerCSharp.Core`, `PowerCSharp.Helpers`, `PowerCSharp.Extensions`)
- **Target framework:** `net8.0`
- **Activate:** call `services.AddCacheDisk(configuration)`. It does not read `PowerFeatures:DiskCache:Enabled`

## Namespaces

- `PowerCSharp.Feature.Cache.Disk` — `DiskCacheService`, `DiskCacheFeatureOptions`, `AddCacheDisk`, `DiskCacheBackgroundService`.
- `PowerCSharp.Feature.Cache.Abstractions` — `IDiskCacheService` contract.
