# PowerCSharp.BuiltInFeatures

![PowerCSharp Built-in Features](https://raw.githubusercontent.com/marioarce/PowerCSharp/develop/docs/images/covers/built-in-features-light.png)

[![NuGet](https://img.shields.io/nuget/v/PowerCSharp.BuiltInFeatures.svg)](https://www.nuget.org/packages/PowerCSharp.BuiltInFeatures)
[![Build](https://github.com/marioarce/PowerCSharp/actions/workflows/ci-cd.yml/badge.svg)](https://github.com/marioarce/PowerCSharp/actions)
[![Coverage](https://codecov.io/gh/marioarce/PowerCSharp/branch/main/graph/badge.svg)](https://codecov.io/gh/marioarce/PowerCSharp)
[![License: MIT](https://img.shields.io/badge/License-MIT-6A35F2.svg)](https://opensource.org/licenses/MIT)
[![Downloads](https://img.shields.io/nuget/dt/PowerCSharp.BuiltInFeatures.svg)](https://www.nuget.org/packages/PowerCSharp.BuiltInFeatures)

Common ASP.NET Core setup, each part behind a flag.

Each part is turned on or off in configuration via
`PowerFeatures:<Key>:Enabled`. To use your own version of one,
turn it off and register a module with a different `FeatureKey`.

## Installation

```bash
dotnet add package PowerCSharp.BuiltInFeatures
```

## Included features

- **CORS** (`PowerFeatures:Cors`) — registers and applies a named CORS policy.

## Usage

```csharp
builder.Services.AddPowerFeatures(builder.Configuration, options =>
{
    options.AddBuiltInFeatures(); // opt the bundle in to auto-discovery
});

var app = builder.Build();
app.UsePowerFeatures();
```

```json
{
  "PowerFeatures": {
    "Cors": { "Enabled": true, "AllowedOrigins": [ "https://example.com" ] }
  }
}
```

## Turn it off

Set `PowerFeatures:Cors:Enabled` to `false`. Flags are read once, at startup.

## Details

- **Package ID:** `PowerCSharp.BuiltInFeatures`
- **Depends on:** `PowerCSharp.Features` + `Microsoft.AspNetCore.App`
- See: `docs/PowerCSharp.Features.Authoring-Guide.md`
