# PowerCSharp.Feature.Cache.Abstractions

![PowerCSharp Cache](https://raw.githubusercontent.com/marioarce/PowerCSharp/develop/docs/images/covers/cache-light.png)

[![NuGet](https://img.shields.io/nuget/v/PowerCSharp.Feature.Cache.Abstractions.svg)](https://www.nuget.org/packages/PowerCSharp.Feature.Cache.Abstractions)
[![Build](https://github.com/marioarce/PowerCSharp/actions/workflows/ci-cd.yml/badge.svg)](https://github.com/marioarce/PowerCSharp/actions)
[![Coverage](https://codecov.io/gh/marioarce/PowerCSharp/branch/main/graph/badge.svg)](https://codecov.io/gh/marioarce/PowerCSharp)
[![License: MIT](https://img.shields.io/badge/License-MIT-6A35F2.svg)](https://opensource.org/licenses/MIT)
[![Downloads](https://img.shields.io/nuget/dt/PowerCSharp.Feature.Cache.Abstractions.svg)](https://www.nuget.org/packages/PowerCSharp.Feature.Cache.Abstractions)

Cache contracts and the NoOp default.

Framework-agnostic contracts and safe-off NoOp implementations for the PowerCSharp Cache feature.

- Targets `netstandard2.0` and `net8.0`, so cache providers can run on **.NET Framework** and **.NET Core**.
- No ASP.NET Core dependency.
- Only dependency is `Microsoft.Extensions.Logging.Abstractions` (required for the `ILogger` parameter on NoOp services).

## Installation

```bash
dotnet add package PowerCSharp.Feature.Cache.Abstractions
```

## Contents

- `ICacheService` — in-memory cache abstraction (with `GetOrCreate` stampede-safe helpers).
- `ICacheStore` — low-level cache store abstraction.
- `IDiskCacheService` — asynchronous disk-backed cache abstraction.
- `CacheProvider` — names the cache backends. It does not select one: the provider package you register does.
- `CacheResult<T>` / `CacheResultReason` — operation result model.
- `CacheEntryMetadata`, `InMemoryCacheEntryMetadata`, `DiskCacheEntryMetadata`, `CacheFileKind` — metadata types.
- `NoOpCacheService` / `NoOpDiskCacheService` — safe-off floors so dependents always resolve.

## Namespaces

This package uses three namespaces; import the ones you need:

```csharp
using PowerCSharp.Feature.Cache.Abstractions;        // ICacheService, IDiskCacheService, CacheResult<T>, metadata
using PowerCSharp.Feature.Cache.Abstractions.Enums;  // CacheProvider, CacheResultReason, CacheEntryPriority
using PowerCSharp.Feature.Cache.Abstractions.NoOp;   // NoOpCacheService, NoOpDiskCacheService
```

> `CacheProvider` is **not** in the root `PowerCSharp.Feature.Cache.Abstractions` namespace; it is in the `.Enums` sub-namespace.

## Providers

- `PowerCSharp.Feature.Cache.BitFaster` — in-memory provider.
- `PowerCSharp.Feature.Cache.Disk` — disk-backed LRU provider.

The ASP.NET feature-module wiring lives in `PowerCSharp.Feature.Cache`.

## Details

- **Package ID:** `PowerCSharp.Feature.Cache.Abstractions`
- **Depends on:** `Microsoft.Extensions.Logging.Abstractions`
- **Target frameworks:** `netstandard2.0` and `net8.0`
