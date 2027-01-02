# PowerCSharp.Operational

![PowerCSharp Operational](https://raw.githubusercontent.com/marioarce/PowerCSharp/develop/docs/images/covers/operational-light.png)

[![NuGet](https://img.shields.io/nuget/v/PowerCSharp.Operational.svg)](https://www.nuget.org/packages/PowerCSharp.Operational)
[![Build](https://github.com/marioarce/PowerCSharp/actions/workflows/ci-cd.yml/badge.svg)](https://github.com/marioarce/PowerCSharp/actions)
[![Coverage](https://codecov.io/gh/marioarce/PowerCSharp/branch/main/graph/badge.svg)](https://codecov.io/gh/marioarce/PowerCSharp)
[![License: MIT](https://img.shields.io/badge/License-MIT-6A35F2.svg)](https://opensource.org/licenses/MIT)
[![Downloads](https://img.shields.io/nuget/dt/PowerCSharp.Operational.svg)](https://www.nuget.org/packages/PowerCSharp.Operational)

Diagnostics, issue capture, logging and HTTP resilience for ASP.NET Core.

Cross-cutting issue capture, in-app diagnostics, structured logging, disk event-log writing, and
HTTP retry/circuit-breaker resilience for ASP.NET Core applications — turned on or off in
configuration.

Pair this package with `PowerCSharp.Operational.Abstractions` (contracts + NoOp) for the
cross-platform contract surface.

## Installation

```bash
dotnet add package PowerCSharp.Operational
```

## Contents

- **`DiagnosticsService`** — per-request diagnostics: trace/breadcrumb/exception/error capture,
  activated via HTTP headers (`debug`, `debugVerbose`, `traceLevel`, `eventLog`, `cacheDisabled`,
  `performance` — see `DiagnosticHeaders`), with sensitive-data masking delegated to
  `PowerCSharp.Feature.Sanitization.Abstractions`.
- **`IssueManager`** — centralized exception/error/breadcrumb capture, forwarding to `IDiagnosticsService`.
- **`DiagnosticsLogger`** / **`DiagnosticsLoggerProvider`** — a custom `ILogger` that forwards to
  diagnostics and (optionally) a platform event log.
- **`EventLogWriter`** / **`EventLogRetentionCleaner`** — background NDJSON disk writer with
  cross-process file locking, and a companion retention-cleanup sweep.
- **`RetryPolicyProvider`** — Polly-based retry + circuit breaker for outbound HTTP calls, using
  decorrelated jitter backoff.
- **`OperationalServiceCollectionExtensions`** — `AddOperational()` / `UseOperational()` explicit DI wiring.
- **`OperationalFeatureModule`** — optional `PowerCSharp.Features` auto-discovery module.

## Usage

```csharp
// Program.cs
builder.Services.AddOperational(builder.Configuration);

var app = builder.Build();
app.UseOperational();
```

```json
// appsettings.json
{
  "PowerFeatures": {
    "Operational": {
      "Enabled": true,
      "LogsBasePath": "C:\\Logs",
      "LogsRetentionDays": 30
    }
  }
}
```

Then, from anywhere with constructor access to `IIssueManager` / `IDiagnosticsService`:

```csharp
using PowerCSharp.Operational.Abstractions;

public class SomeService(IIssueManager issueManager, IDiagnosticsService diagnostics)
{
    public async Task DoWorkAsync()
    {
        try
        {
            diagnostics.AddBreadcrumb("Starting work", category: "SomeService");
            // ...
        }
        catch (Exception ex)
        {
            issueManager.CaptureException(ex);
            throw;
        }
    }
}
```

### Optional: Features Framework integration

```csharp
builder.Services.AddPowerFeatures(builder.Configuration, options =>
{
    options.ScanAssemblies(typeof(OperationalFeatureModule).Assembly);
});
```

## Design notes

- **No static service locator.** Unlike the source implementation this package was built from,
  `IDiagnosticsService` and `IIssueManager` are constructor-injected. The one deliberate exception
  is `DiagnosticsLogger`, which resolves `IDiagnosticsService` from `HttpContext.RequestServices` at
  each log call — the standard, narrowly-scoped pattern for bridging a singleton-lifetime `ILogger`
  to per-request scoped services, not a general-purpose locator.
- **`EventLogWriter` is a DI singleton**, not a hand-rolled static `Instance` — every dependency it
  needs is itself singleton-safe.
- **Correlation id is a known v1 gap**, marked with `// TODO` at each call site. No PowerCSharp
  correlation-id abstraction exists yet; this is tracked for a future phase rather than silently
  dropped or half-ported from a Sentry-coupled origin.
- **No Windows Event Log code lives in this package.** `IEventViewerService` defaults to
  `NoOpEventViewerService`; a future `PowerCSharp.Operational.WinEventLog` provider package supplies
  the real Windows implementation. See `docs/PowerCSharp.Operational.Architecture.md`.

## Turn it off

Set `PowerFeatures:Operational:Enabled` to `false`. The NoOp defaults are registered instead, so every call site keeps working.

## Details

- **Package ID:** `PowerCSharp.Operational`
- **Depends on:** `PowerCSharp.Operational.Abstractions`, `PowerCSharp.Features.Abstractions`, `PowerCSharp.Feature.Sanitization.Abstractions`, `Polly`
- **Target framework:** `net8.0` (requires an ASP.NET Core host)
