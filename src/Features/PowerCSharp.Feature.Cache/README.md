# PowerCSharp.Feature.Cache

![PowerCSharp Cache](https://raw.githubusercontent.com/marioarce/PowerCSharp/develop/docs/images/covers/cache-light.png)

[![NuGet](https://img.shields.io/nuget/v/PowerCSharp.Feature.Cache.svg)](https://www.nuget.org/packages/PowerCSharp.Feature.Cache)
[![Build](https://github.com/marioarce/PowerCSharp/actions/workflows/ci-cd.yml/badge.svg)](https://github.com/marioarce/PowerCSharp/actions)
[![Coverage](https://codecov.io/gh/marioarce/PowerCSharp/branch/main/graph/badge.svg)](https://codecov.io/gh/marioarce/PowerCSharp)
[![License: MIT](https://img.shields.io/badge/License-MIT-6A35F2.svg)](https://opensource.org/licenses/MIT)
[![Downloads](https://img.shields.io/nuget/dt/PowerCSharp.Feature.Cache.svg)](https://www.nuget.org/packages/PowerCSharp.Feature.Cache)

The Cache feature module and its options.

Cache feature module, options, and ASP.NET Core wiring — **no third-party dependencies**.

Pair this package with `PowerCSharp.Feature.Cache.Abstractions` (contracts + NoOp) and a provider package (e.g. `PowerCSharp.Feature.Cache.BitFaster`) to store data. The registration call, such as `AddCacheBitFaster()`, chooses the backend.

## Installation

```bash
dotnet add package PowerCSharp.Feature.Cache
```

## Contents

- **`CacheFeatureOptions`** — options bound from `PowerFeatures:Cache`.
- **`CacheFeatureModule`** — auto-discoverable module; registers a NoOp floor so dependents always resolve.
- **`AddCacheFeature`** — explicit registration extension.

## Namespaces

- `PowerCSharp.Feature.Cache` — options, module, and extension methods.

> The contracts (`ICacheService`, `IDiskCacheService`) and the NoOp implementations live in `PowerCSharp.Feature.Cache.Abstractions`.

## Usage

```csharp
using PowerCSharp.Feature.Cache;
using PowerCSharp.Feature.Cache.BitFaster;   // package PowerCSharp.Feature.Cache.BitFaster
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

## Turn it off

Don't register a provider. Without `AddCacheBitFaster()` or `AddCacheDisk()`, every read is a miss and every write does nothing, so your code keeps working.

## Details

- **Package ID:** `PowerCSharp.Feature.Cache`
- **Depends on:** `PowerCSharp.Features.Abstractions` + `PowerCSharp.Feature.Cache.Abstractions`
- **Target framework:** `net8.0` (requires ASP.NET Core host)
- See: `docs/PowerCSharp.Features.Authoring-Guide.md`
