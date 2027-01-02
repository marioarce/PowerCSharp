# PowerCSharp.Extensions.AspNetCore API Documentation

## Overview

PowerCSharp.Extensions.AspNetCore provides ASP.NET Core specific extension methods that require ASP.NET Core dependencies. This package focuses on configuration and URL handling that are specifically designed for modern ASP.NET Core applications.

**Recent Improvements (v0.3.0):**
- **Package Separation**: Extracted from PowerCSharp.Extensions for cleaner dependency management
- **Enhanced Performance**: Optimized HTTP operations and configuration handling
- **Better Integration**: Improved ASP.NET Core dependency injection support
- **Updated Dependencies**: All Microsoft.Extensions packages updated to .NET 8.0 compatible versions
- **Improved Documentation**: Comprehensive usage examples and best practices

## Target Framework

- **.NET 8.0** - Leverages the latest ASP.NET Core features and optimizations

## Dependencies

- **PowerCSharp.Core** v0.3.0 - Shared interfaces and base functionality
- **Microsoft.AspNetCore.WebUtilities** v8.0.34 - URL query string manipulation and web utilities
- **Microsoft.Extensions.Configuration.Abstractions** v8.0.0 - Configuration support
- **Microsoft.Extensions.Configuration.Binder** v8.0.0 - Configuration binding
- **Microsoft.Extensions.DependencyInjection** v8.0.0 - Dependency injection support
- **Microsoft.Extensions.Options** v8.0.0 - Options pattern support

## Recent Updates (v0.3.0)

- **Package Compatibility**: Resolved NuGet package compatibility issues for .NET 8.0
- **Dependency Updates**: Updated all Microsoft.Extensions packages to v8.0.x for full .NET 8.0 compatibility
- **Build Improvements**: Enhanced package generation with symbol packages

## Namespaces

### PowerCSharp.Extensions.AspNetCore.Extensions

Extension methods for `IConfiguration`, `IServiceProvider`, `Uri`, and exceptions.

### PowerCSharp.Extensions.AspNetCore.Helpers

`EnvironmentHelper`, for environment variables and information about the machine.

## API Reference

### Configuration Extensions

#### ConfigurationExtensions

Located in: `PowerCSharp.Extensions.AspNetCore.Extensions`

##### GetOptions<TOptions>(this IConfiguration configuration, string sectionPath)

Gets options from IConfiguration object using the specified configuration section path.

**Parameters:**
- `configuration` (IConfiguration): The IConfiguration object to read from
- `sectionPath` (string): The configuration section path to use

**Returns:**
- `TOptions`: The configured options object

**Type Parameters:**
- `TOptions`: The type of options to retrieve. Must implement IAppOptions

**Exceptions:**
- `ArgumentNullException`: Thrown when configuration is null
- `ArgumentException`: Thrown when sectionPath is null or whitespace
- `InvalidOperationException`: Thrown when configuration binding fails

**Example:**
```csharp
using Microsoft.Extensions.Configuration;
using PowerCSharp.Core.Interfaces.Extensions.Configuration;
using PowerCSharp.Extensions.AspNetCore.Extensions;

public class AppSettings : IAppOptions
{
    public string ConfigSectionPath => "AppSettings";
    public string ApiUrl { get; set; } = "";
    public int MaxRetries { get; set; } = 3;
}

var configuration = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json")
    .Build();

var settings = configuration.GetOptions<AppSettings>("AppSettings");
```

### Network Extensions

#### UriExtensions

Located in: `PowerCSharp.Extensions.AspNetCore.Extensions`

##### AddParameter(this Uri url, string parameterName, string parameterValue)

Adds the specified parameter to the query string of the URI.

**Parameters:**
- `url` (Uri): The base URI to add the parameter to
- `parameterName` (string): The name of the parameter to add
- `parameterValue` (string): The value for the parameter to add

**Returns:**
- `Uri`: A new URI with the added parameter in the query string

**Example:**
```csharp
using PowerCSharp.Extensions.AspNetCore.Extensions;

var baseUrl = new Uri("https://api.example.com/users");
var urlWithPage = baseUrl.AddParameter("page", "2");
var urlWithFilters = urlWithPage.AddParameter("search", "john");
// Result: https://api.example.com/users?page=2&search=john
```

**Notes:**
- Automatically handles URL encoding of parameter values
- Preserves existing query string parameters
- Creates a new Uri instance (immutable operation)

#### HTTP extensions in other packages

- `IsSuccessful`, `IsClientError`, `IsServerError`, and `IsRedirect` for `HttpStatusCode` are in `PowerCSharp.Extensions`, in the namespace `PowerCSharp.Extensions.Http`. See [PowerCSharp.Extensions](PowerCSharp.Extensions.md).
- `Clone` and `CloneAsync` for `HttpRequestMessage` are in `PowerCSharp.Compatibility`, for .NET Framework. See [PowerCSharp.Compatibility](PowerCSharp.Compatibility.md).

### Helpers

#### EnvironmentHelper

Namespace: `PowerCSharp.Extensions.AspNetCore.Helpers`

```csharp
string logLevel = EnvironmentHelper.GetEnvironmentVariable("LOG_LEVEL", "Information"); // the default if it is not set
bool isDevelopment = EnvironmentHelper.IsDevelopment(); // ASPNETCORE_ENVIRONMENT, then DOTNET_ENVIRONMENT
string machineName = EnvironmentHelper.GetSafeMachineName(); // other characters than letters, digits, - and _ become _
```

## Usage Patterns

### Configuration Management

```csharp
public class DatabaseSettings : IAppOptions
{
    public string ConfigSectionPath => "DatabaseSettings";
    public string ConnectionString { get; set; } = "";
    public int CommandTimeout { get; set; } = 30;
    public bool EnableRetry { get; set; } = true;
}

// In Program.cs
var dbSettings = builder.Configuration.GetOptions<DatabaseSettings>("DatabaseSettings");

builder.Services.Configure<DatabaseSettings>(builder.Configuration.GetSection("DatabaseSettings"));

// Use settings
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(dbSettings.ConnectionString));
```

### HTTP Client with Retry Logic

```csharp
// IsServerError is in PowerCSharp.Extensions
using PowerCSharp.Extensions.Http;

public class ResilientApiClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<ResilientApiClient> _logger;

    public ResilientApiClient(HttpClient httpClient, ILogger<ResilientApiClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<T?> GetWithRetryAsync<T>(string endpoint, int maxRetries = 3)
    {
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
                var response = await _httpClient.SendAsync(request);
                
                if (response.IsSuccessStatusCode)
                {
                    return await response.Content.ReadFromJsonAsync<T>();
                }
                
                if (!response.StatusCode.IsServerError())
                {
                    break; // Only server errors can succeed on a retry
                }
                
                _logger.LogWarning("Request failed with status {StatusCode}, attempt {Attempt}/{MaxRetries}", 
                    response.StatusCode, attempt, maxRetries);
                
                if (attempt < maxRetries)
                {
                    await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)));
                }
            }
            catch (Exception ex) when (attempt < maxRetries)
            {
                _logger.LogError(ex, "Request failed on attempt {Attempt}", attempt);
                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)));
            }
        }
        
        throw new HttpRequestException($"Failed to get {endpoint} after {maxRetries} attempts");
    }
}
```

### URL Building with Query Parameters

```csharp
public class UrlBuilder
{
    public Uri BuildSearchUrl(string baseUrl, SearchParameters parameters)
    {
        var uri = new Uri(baseUrl);
        
        if (!string.IsNullOrEmpty(parameters.Query))
        {
            uri = uri.AddParameter("q", parameters.Query);
        }
        
        if (parameters.Page > 1)
        {
            uri = uri.AddParameter("page", parameters.Page.ToString());
        }
        
        if (parameters.PageSize != 20)
        {
            uri = uri.AddParameter("size", parameters.PageSize.ToString());
        }
        
        if (parameters.SortBy != "relevance")
        {
            uri = uri.AddParameter("sort", parameters.SortBy);
        }
        
        if (parameters.SortDescending)
        {
            uri = uri.AddParameter("order", "desc");
        }
        
        return uri;
    }
}
```

## Best Practices

### Configuration

1. **Always validate options** after loading them from configuration
2. **Use strongly-typed options classes** that implement IAppOptions
3. **Provide sensible defaults** for optional configuration values
4. **Use environment-specific configuration** files for different deployment scenarios

### HTTP Operations

1. **Create a new HttpRequestMessage for each retry** - it can only be sent once
2. **Check status code categories** with the extension methods of `PowerCSharp.Extensions`
3. **Implement proper error handling** with exponential backoff for retries

### URL Manipulation

1. **Chain AddParameter() calls** for multiple query parameters
2. **Let the extension handle encoding** - don't pre-encode parameter values
3. **Use Uri objects** instead of string concatenation for URL building

## Performance Considerations

- **ConfigurationExtensions.GetOptions()** uses efficient reflection-based binding
- **UriExtensions.AddParameter()** creates new Uri instances (immutable)

## Thread Safety

All extension methods in PowerCSharp.Extensions.AspNetCore are thread-safe when used with immutable data structures. Configuration operations should be performed during application startup, and HTTP operations should use proper synchronization when shared across threads.

## Error Handling

The extensions provide comprehensive error handling:

- **ArgumentNullException** for null parameters
- **ArgumentException** for invalid parameter values
- **InvalidOperationException** for configuration binding failures
- **Meaningful error messages** to aid debugging

## See Also

- [PowerCSharp.Core API Documentation](PowerCSharp.Core.md) - Core interfaces and models
- [PowerCSharp.Extensions API Documentation](PowerCSharp.Extensions.md) - Cross-platform extensions
- [Microsoft.Extensions.Configuration](https://docs.microsoft.com/en-us/dotnet/api/microsoft.extensions.configuration) - Official configuration documentation
- [Microsoft.AspNetCore.WebUtilities](https://docs.microsoft.com/en-us/aspnet/core/fundamentals/http-requests) - Official web utilities documentation
