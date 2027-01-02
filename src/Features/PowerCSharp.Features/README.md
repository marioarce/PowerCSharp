# PowerCSharp.Features

![PowerCSharp Features](https://raw.githubusercontent.com/marioarce/PowerCSharp/develop/docs/images/covers/features-light.png)

[![NuGet](https://img.shields.io/nuget/v/PowerCSharp.Features.svg)](https://www.nuget.org/packages/PowerCSharp.Features)
[![Build](https://github.com/marioarce/PowerCSharp/actions/workflows/ci-cd.yml/badge.svg)](https://github.com/marioarce/PowerCSharp/actions)
[![Coverage](https://codecov.io/gh/marioarce/PowerCSharp/branch/main/graph/badge.svg)](https://codecov.io/gh/marioarce/PowerCSharp)
[![License: MIT](https://img.shields.io/badge/License-MIT-6A35F2.svg)](https://opensource.org/licenses/MIT)
[![Downloads](https://img.shields.io/nuget/dt/PowerCSharp.Features.svg)](https://www.nuget.org/packages/PowerCSharp.Features)

Reads feature flags at startup and registers the features that are on.

The Features engine: feature discovery (hybrid auto-scan + explicit), composite flag resolution,
DI orchestration, a feature registry, and diagnostics.

## Installation

```bash
dotnet add package PowerCSharp.Features
```

## Host integration

```csharp
builder.Services.AddPowerFeatures(builder.Configuration, options =>
{
    options.ScanAssemblies(typeof(CacheFeatureModule).Assembly); // opt-in auto-discovery
    options.Override("Cache", true);                              // optional explicit override
    options.EnableDiagnosticsEndpoint();                          // opt-in, off by default
});

var app = builder.Build();
app.UsePowerFeatures(); // applies enabled features' middleware in Order
```

## Flag resolution (highest precedence first)

1. Explicit code override (`options.Override`)
2. Custom `IFeatureFlagProvider` (`options.AddFlagProvider`)
3. Environment variables (`POWERFEATURES__<KEY>__ENABLED`)
4. `appsettings` (`PowerFeatures:<Key>:Enabled`)
5. Feature default

## Turn it off

Set `PowerFeatures:<Key>:Enabled` to `false` in `appsettings.json`, or set the environment variable `POWERFEATURES__<KEY>__ENABLED`. Flags are read once, at startup.

## Details

- **Package ID:** `PowerCSharp.Features`
- **Depends on:** `PowerCSharp.Features.Abstractions`
- See: `docs/PowerCSharp.Features.Architecture.md`, `docs/PowerCSharp.Features.FlagReference.md`
