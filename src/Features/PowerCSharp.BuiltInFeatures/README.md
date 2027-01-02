# PowerCSharp.BuiltInFeatures

![PowerCSharp Banner](https://raw.githubusercontent.com/marioarce/PowerCSharp/0191ee12092c28ccf5a578e59977583117a3ff00/docs/images/PowerCSharp_Banner.png)

Bundle of lightweight ASP.NET Core capabilities. Each one is turned on or off in configuration via
`PowerFeatures:<Key>:Enabled`. To use your own version of one,
turn it off and register a module with a different `FeatureKey`.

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

## Details

- **Package ID:** `PowerCSharp.BuiltInFeatures`
- **Depends on:** `PowerCSharp.Features` + `Microsoft.AspNetCore.App`
- See: `docs/PowerCSharp.Features.Authoring-Guide.md`
