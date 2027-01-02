# PowerCSharp.Feature.Cache.Disk

![PowerCSharp Cache](https://raw.githubusercontent.com/marioarce/PowerCSharp/develop/docs/images/covers/cache-light.png)

[![NuGet](https://img.shields.io/nuget/v/PowerCSharp.Feature.Cache.Disk.svg)](https://www.nuget.org/packages/PowerCSharp.Feature.Cache.Disk)
[![Build](https://github.com/marioarce/PowerCSharp/actions/workflows/ci-cd.yml/badge.svg)](https://github.com/marioarce/PowerCSharp/actions)
[![Coverage](https://codecov.io/gh/marioarce/PowerCSharp/branch/main/graph/badge.svg)](https://codecov.io/gh/marioarce/PowerCSharp)
[![License: MIT](https://img.shields.io/badge/License-MIT-6A35F2.svg)](https://opensource.org/licenses/MIT)
[![Downloads](https://img.shields.io/nuget/dt/PowerCSharp.Feature.Cache.Disk.svg)](https://www.nuget.org/packages/PowerCSharp.Feature.Cache.Disk)

Disk cache provider that survives restarts.

- Targets `net8.0`, so it runs on **.NET 8.0 and later**.
- Atomic writes (temp file + `File.Move`) so readers never see partial files.
- LRU eviction with configurable count cap and TTL expiry.
- Background cleanup via portable timer (all TFMs) + `IHostedService` on net8.0 for graceful shutdown.
- Single JSON index file for fast lookups.
- Locking per key, inside one process.
- `EnableCrossProcessLocking` lets processes on the same machine share a cache directory. It is off by default.

## Installation

```bash
dotnet add package PowerCSharp.Feature.Cache.Disk
```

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

## Turn it off

Don't call `AddCacheDisk(...)`. With `PowerCSharp.Feature.Cache` registered, `IDiskCacheService` then resolves to the NoOp default.

## Details

- **Package ID:** `PowerCSharp.Feature.Cache.Disk`
- **Depends on:** `PowerCSharp.Feature.Cache.Abstractions` (+ `PowerCSharp.Core`, `PowerCSharp.Helpers`, `PowerCSharp.Extensions`)
- **Target framework:** `net8.0`
- **Activate:** call `services.AddCacheDisk(configuration)`. It does not read `PowerFeatures:DiskCache:Enabled`

## Namespaces

- `PowerCSharp.Feature.Cache.Disk` — `DiskCacheService`, `DiskCacheFeatureOptions`, `AddCacheDisk`, `DiskCacheBackgroundService`.
- `PowerCSharp.Feature.Cache.Abstractions` — `IDiskCacheService` contract.
