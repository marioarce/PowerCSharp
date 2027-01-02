# PowerCSharp.Feature.Sanitization.Abstractions

![PowerCSharp Sanitization](https://raw.githubusercontent.com/marioarce/PowerCSharp/develop/docs/images/covers/sanitization-light.png)

[![NuGet](https://img.shields.io/nuget/v/PowerCSharp.Feature.Sanitization.Abstractions.svg)](https://www.nuget.org/packages/PowerCSharp.Feature.Sanitization.Abstractions)
[![Build](https://github.com/marioarce/PowerCSharp/actions/workflows/ci-cd.yml/badge.svg)](https://github.com/marioarce/PowerCSharp/actions)
[![Coverage](https://codecov.io/gh/marioarce/PowerCSharp/branch/main/graph/badge.svg)](https://codecov.io/gh/marioarce/PowerCSharp)
[![License: MIT](https://img.shields.io/badge/License-MIT-6A35F2.svg)](https://opensource.org/licenses/MIT)
[![Downloads](https://img.shields.io/nuget/dt/PowerCSharp.Feature.Sanitization.Abstractions.svg)](https://www.nuget.org/packages/PowerCSharp.Feature.Sanitization.Abstractions)

Cleans input for logs, file paths and regular expressions.

Framework-agnostic sanitization engine, contracts, and safe-off NoOp implementation for the PowerCSharp Sanitization feature. Covers log injection (CWE-117), file-path traversal (CWE-22), sensitive-data exposure (CWE-200), and regex-injection/ReDoS (CWE-400/CWE-730).

- Targets `netstandard2.0` and `net8.0`, so the engine can run on **.NET Framework** and **.NET Core** — including hot-path logging call sites that reference nothing else.
- No ASP.NET Core dependency.
- Only dependencies are `Microsoft.Extensions.Logging.Abstractions` (the `ILogger` parameter on the NoOp service) and `System.Text.Json` (used internally by the log-injection JSON-encoding strategy).
- The engine is fail-safe: sanitization methods never throw. Only `SanitizeForFilePath` and `SanitizeForRegexInjection` can reject an input (via `IsRejected` on the result), and only under strict validation.

## Installation

```bash
dotnet add package PowerCSharp.Feature.Sanitization.Abstractions
```

## Contents

- `SanitizationEngine` — static, partial engine class. Callable directly with no DI/configuration required; optionally wired to host configuration via `SetConfigurationProvider`.
- `SanitizationExtensions` — string extension methods (`SanitizeForLog`, `SanitizeForFilePath`, `SanitizeForSensitiveData`, `SanitizeForRegexInjection`, and `*WithDetails` variants, plus `Mask`). The primary call-site API — no DI required.
- `ISanitizationService` — DI-facing contract wrapping the engine, sourced from host configuration.
- `ISanitizationSettingsProvider` — bridges a host's configuration/options system into the engine.
- `SanitizationSettings` — the full configurable surface for every sanitization concern.
- `SanitizationResult` / `SensitiveDataResult` — operation result models (`Unchanged` / `Modified` / `Rejected` factories).
- `SanitizationType`, `SanitizationStrategy`, `SensitiveDataDetectionStrictness` — enums.
- `NoOpSanitizationService` — safe-off floor so dependents always resolve when the feature is disabled.

## Namespaces

```csharp
using PowerCSharp.Feature.Sanitization.Abstractions;        // SanitizationEngine, SanitizationExtensions, SanitizationSettings, results
using PowerCSharp.Feature.Sanitization.Abstractions.Enums;  // SanitizationType, SanitizationStrategy, SensitiveDataDetectionStrictness
using PowerCSharp.Feature.Sanitization.Abstractions.NoOp;   // NoOpSanitizationService
```

## Usage without DI

```csharp
using PowerCSharp.Feature.Sanitization.Abstractions;

string safeForLog = untrustedInput.SanitizeForLog();              // CWE-117
string safeForPath = untrustedSegment.SanitizeForFilePath();       // CWE-22 (throws if rejected under strict validation)
string masked = payload.SanitizeForSensitiveData();                // CWE-200
string safePattern = untrustedPattern.SanitizeForRegexInjection(); // CWE-400/CWE-730
```

Every method accepts an optional `SanitizationSettings` argument; when omitted, it uses whatever was wired via `SanitizationEngine.SetConfigurationProvider` (see `PowerCSharp.Feature.Sanitization`), or built-in defaults otherwise.

## Feature module

The Features-Framework module (options, DI wiring, ASP.NET Core integration) lives in `PowerCSharp.Feature.Sanitization`. This package has no dependency on it and works standalone.

## Details

- **Package ID:** `PowerCSharp.Feature.Sanitization.Abstractions`
- **Depends on:** `Microsoft.Extensions.Logging.Abstractions`, `System.Text.Json`
- **Target frameworks:** `netstandard2.0` and `net8.0`
