# PowerCSharp.Feature.Cache.BitFaster

![PowerCSharp Cache](https://raw.githubusercontent.com/marioarce/PowerCSharp/develop/docs/images/covers/cache-light.png)

[![NuGet](https://img.shields.io/nuget/v/PowerCSharp.Feature.Cache.BitFaster.svg)](https://www.nuget.org/packages/PowerCSharp.Feature.Cache.BitFaster)
[![Build](https://github.com/marioarce/PowerCSharp/actions/workflows/ci-cd.yml/badge.svg)](https://github.com/marioarce/PowerCSharp/actions)
[![Coverage](https://codecov.io/gh/marioarce/PowerCSharp/branch/main/graph/badge.svg)](https://codecov.io/gh/marioarce/PowerCSharp)
[![License: MIT](https://img.shields.io/badge/License-MIT-6A35F2.svg)](https://opensource.org/licenses/MIT)
[![Downloads](https://img.shields.io/nuget/dt/PowerCSharp.Feature.Cache.BitFaster.svg)](https://www.nuget.org/packages/PowerCSharp.Feature.Cache.BitFaster)

In-memory LRU cache provider, built on BitFaster.Caching.

The `BitFaster.Caching` dependency stays in this package and never enters applications that do not reference it.

## Installation

```bash
dotnet add package PowerCSharp.Feature.Cache.BitFaster
```

## Usage

```csharp
using PowerCSharp.Feature.Cache;
using PowerCSharp.Feature.Cache.BitFaster;
using PowerCSharp.Features;

builder.Services
    .AddPowerFeatures(builder.Configuration, o => o.ScanAssemblies(typeof(CacheFeatureModule).Assembly))
    .AddCacheBitFaster(builder.Configuration);
```

```json
{
  "PowerFeatures": {
    "Cache": { "Enabled": true, "Capacity": 1000 }
  }
}
```

## Expiry

Pass a `ttl` to `Set`, `SetAsync`, `GetOrCreate` or `GetOrCreateAsync` to make an entry expire that long
after it was written. An expired entry is never returned: reads miss, `GetWithResult` reports `IsExpired`,
and `GetOrCreate` calls the factory again. Without a `ttl`, an entry stays until it is evicted.

## Isolation

- Don't reference this package → `BitFaster.Caching` is absent from the dependency tree (Layer 1).
- Reference it but don't call `AddCacheBitFaster(...)` → the NoOp floor from `PowerCSharp.Feature.Cache.Abstractions` is used.
- `AddCacheBitFaster(...)` does not read `PowerFeatures:Cache:Enabled`. To let configuration decide, check the flag before you call it.

## Provider-only usage

You can use this provider without the ASP.NET Core module:

```csharp
using PowerCSharp.Feature.Cache.Abstractions;
using PowerCSharp.Feature.Cache.BitFaster;

services.AddCacheBitFaster(configuration);
```

## Details

- **Package ID:** `PowerCSharp.Feature.Cache.BitFaster`
- **Depends on:** `PowerCSharp.Feature.Cache.Abstractions` + `BitFaster.Caching`
- **Activate:** call `AddCacheBitFaster(...)`
