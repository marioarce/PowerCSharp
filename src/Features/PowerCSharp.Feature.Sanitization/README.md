# PowerCSharp.Feature.Sanitization

![PowerCSharp Sanitization](https://raw.githubusercontent.com/marioarce/PowerCSharp/develop/docs/images/covers/sanitization-light.png)

[![NuGet](https://img.shields.io/nuget/v/PowerCSharp.Feature.Sanitization.svg)](https://www.nuget.org/packages/PowerCSharp.Feature.Sanitization)
[![Build](https://github.com/marioarce/PowerCSharp/actions/workflows/ci-cd.yml/badge.svg)](https://github.com/marioarce/PowerCSharp/actions)
[![Coverage](https://codecov.io/gh/marioarce/PowerCSharp/branch/main/graph/badge.svg)](https://codecov.io/gh/marioarce/PowerCSharp)
[![License: MIT](https://img.shields.io/badge/License-MIT-6A35F2.svg)](https://opensource.org/licenses/MIT)
[![Downloads](https://img.shields.io/nuget/dt/PowerCSharp.Feature.Sanitization.svg)](https://www.nuget.org/packages/PowerCSharp.Feature.Sanitization)

The Sanitization feature module and its dependency injection setup.

Sanitization feature module, options, and DI/ASP.NET Core wiring for the PowerCSharp Sanitization feature.

Pair this package with `PowerCSharp.Feature.Sanitization.Abstractions` (engine + contracts + NoOp). Unlike the Cache feature family, Sanitization has no swappable-backend provider package — this module registers the concrete implementation directly.

## Installation

```bash
dotnet add package PowerCSharp.Feature.Sanitization
```

## Contents

- **`SanitizationFeatureOptions`** — options bound from `PowerFeatures:Sanitization`, mirroring the full `SanitizationSettings` surface.
- **`SanitizationFeatureModule`** — auto-discoverable module; registers the real service when enabled, `NoOpSanitizationService` when disabled.
- **`SanitizationService`** — the DI-facing `ISanitizationService` implementation, delegating to the engine.
- **`SanitizationSettingsProvider`** — bridges bound options into `SanitizationSettings` for the engine.
- **`SanitizationFeatureExtensions.AddSanitizationFeature`** — explicit registration extension; registers the real service directly (no NoOp floor, since there is no separate provider package to defer to).
- **`SanitizationEngineServiceProviderExtensions.ConfigureSanitizationEngine`** — wires the DI-resolved settings provider into the static `SanitizationEngine`, so extension-method call sites (`input.SanitizeForLog()`) also reflect host configuration.

## Namespaces

- `PowerCSharp.Feature.Sanitization` — options, module, service, and extension methods.

> The engine, contracts, and NoOp implementation live in `PowerCSharp.Feature.Sanitization.Abstractions`.

## Usage

### Auto-discovery (ASP.NET Core)

```csharp
using PowerCSharp.Feature.Sanitization;
using PowerCSharp.Features;

builder.Services.AddPowerFeatures(builder.Configuration, o =>
    o.ScanAssemblies(typeof(SanitizationFeatureModule).Assembly));

var app = builder.Build();
app.UsePowerFeatures(); // also wires the static engine via ConfigurePipeline
```

### Explicit registration

```csharp
using PowerCSharp.Feature.Sanitization;

builder.Services.AddSanitizationFeature(builder.Configuration);

var app = builder.Build();
app.Services.ConfigureSanitizationEngine(); // wire the static engine explicitly
```

```json
{
  "PowerFeatures": {
    "Sanitization": {
      "Enabled": true,
      "EnableLogSanitization": true,
      "EnableFilePathSanitization": true,
      "EnableSensitiveDataDetection": true,
      "EnableRegexSanitization": true
    }
  }
}
```

Then resolve `ISanitizationService` from DI, or call the extension methods in `PowerCSharp.Feature.Sanitization.Abstractions` directly — both reflect the same configuration once `ConfigureSanitizationEngine` has run.

## Turn it off

With auto-discovery, set `PowerFeatures:Sanitization:Enabled` to `false`. `ISanitizationService` then resolves to the NoOp default. `AddSanitizationFeature(...)` always registers the real service.

## Details

- **Package ID:** `PowerCSharp.Feature.Sanitization`
- **Depends on:** `PowerCSharp.Features.Abstractions` + `PowerCSharp.Feature.Sanitization.Abstractions`
- **Target framework:** `net8.0` (requires ASP.NET Core host)
- See: `docs/PowerCSharp.Features.Authoring-Guide.md`, `docs/PowerCSharp.Feature.Sanitization.md`
