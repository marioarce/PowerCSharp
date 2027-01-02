# PowerCSharp.Features.Abstractions

![PowerCSharp Features](https://raw.githubusercontent.com/marioarce/PowerCSharp/develop/docs/images/covers/features-light.png)

[![NuGet](https://img.shields.io/nuget/v/PowerCSharp.Features.Abstractions.svg)](https://www.nuget.org/packages/PowerCSharp.Features.Abstractions)
[![Build](https://github.com/marioarce/PowerCSharp/actions/workflows/ci-cd.yml/badge.svg)](https://github.com/marioarce/PowerCSharp/actions)
[![Coverage](https://codecov.io/gh/marioarce/PowerCSharp/branch/main/graph/badge.svg)](https://codecov.io/gh/marioarce/PowerCSharp)
[![License: MIT](https://img.shields.io/badge/License-MIT-6A35F2.svg)](https://opensource.org/licenses/MIT)
[![Downloads](https://img.shields.io/nuget/dt/PowerCSharp.Features.Abstractions.svg)](https://www.nuget.org/packages/PowerCSharp.Features.Abstractions)

Contracts for writing PowerCSharp feature modules.

Zero third-party dependencies so any feature
can reference it cheaply (it relies only on the shared ASP.NET Core framework).

## Installation

```bash
dotnet add package PowerCSharp.Features.Abstractions
```

## Contents

- **`IFeatureModule`** — the unit a feature implements to self-register (`ConfigureServices`, optional `ConfigurePipeline`).
- **`IFeatureFlagProvider`** — flag access with typed variants (`FeatureFlagValue`), not boolean-only.
- **`FeatureFlagValue` / `FeatureFlagSource`** — resolved value plus the source that produced it (for diagnostics).
- **`FeatureOptionsBase`** — base for a feature's typed options bound from `PowerFeatures:<Key>`.
- **`FeatureDescriptor` / `FeatureTier`** — metadata for the registry and diagnostics.
- **`IFeatureRegistrationContext` / `IFeaturePipelineContext`** — wiring surfaces passed to a module.

## Details

- **Package ID:** `PowerCSharp.Features.Abstractions`
- **Dependencies:** none (framework reference only)
- See: `docs/PowerCSharp.Features.Architecture.md`
