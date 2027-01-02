# PowerCSharp.Helpers - Detailed Documentation

## Overview

PowerCSharp.Helpers provides helper classes for hashing, JSON operations, and running async code from sync code.

**Recent Improvements (v0.2.0):**
- **Enhanced Security**: Improved cryptographic implementations with better error handling
- **Performance Gains**: Optimized JSON serialization and deserialization
- **Better Documentation**: Comprehensive usage examples and security best practices

## Architecture

### Design Principles

1. **Simple Hashing**: `CryptoHelper` computes checksums. It is not for passwords or secrets
2. **Error Resilience**: The `JsonHelper` methods return a fallback value instead of throwing
3. **Performance Optimized**: Efficient implementations for common scenarios
4. **Thread Safety**: All operations are thread-safe when used correctly
5. **Zero Dependencies**: Minimal external dependencies for maximum compatibility

### Namespace Structure

```
PowerCSharp.Helpers/
├── CryptoHelper.cs
├── JsonHelper.cs
├── AsyncHelper.cs
└── (future helpers)
```

## Class Documentation

### CryptoHelper

Computes hashes and generates random strings.

#### Security Considerations

- **SHA256**: For checksums and data integrity. Do not use it for passwords, because it is too fast
- **MD5**: For compatibility with older systems only. It is not secure
- **Random strings**: `GenerateRandomString` uses `System.Random`, which can be predicted. Do not use it for passwords, tokens, or keys

#### Methods

##### ComputeSHA256

```csharp
public static string ComputeSHA256(string input)
```

**Purpose**: Computes the SHA256 hash of a string.

**Parameters**:
- `input`: The input string to hash

**Returns**: Base64 encoded SHA256 hash

**Security Notes**:
- Uses System.Security.Cryptography.SHA256
- Input is encoded using UTF-8
- Output is Base64 encoded for safe transport
- Do not use it to store passwords. Use `Rfc2898DeriveBytes` or the ASP.NET Core `PasswordHasher<TUser>`

**Examples**:

```csharp
// Checksum of a text
string checksum = CryptoHelper.ComputeSHA256("content to check");
Console.WriteLine($"SHA256: {checksum}");
```

##### ComputeMD5

```csharp
public static string ComputeMD5(string input)
```

**Purpose**: Computes MD5 hash of a string (for legacy compatibility only).

**Parameters**:
- `input`: The input string to hash

**Returns**: Hexadecimal MD5 hash

**Security Notes**:
- **Not secure**. Use only for legacy compatibility
- Suitable for file checksums and non-security applications
- Do not use for password hashing or security-critical operations

**Examples**:

```csharp
// Basic usage (legacy compatibility only)
string data = "test data";
string md5Hash = CryptoHelper.ComputeMD5(data);
Console.WriteLine($"MD5: {md5Hash}");

// In a file integrity checker (non-security use)
public class FileIntegrityChecker
{
    public string CalculateFileChecksum(string filePath)
    {
        string content = File.ReadAllText(filePath);
        return CryptoHelper.ComputeMD5(content);
    }
    
    public bool VerifyFileIntegrity(string filePath, string expectedChecksum)
    {
        try
        {
            string actualChecksum = CalculateFileChecksum(filePath);
            return actualChecksum.Equals(expectedChecksum, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
```

##### GenerateRandomString

```csharp
public static string GenerateRandomString(int length)
```

**Purpose**: Generates a random alphanumeric string, for example for test data or sample names.

**Parameters**:
- `length`: The length of the string

**Returns**: A string with uppercase letters, lowercase letters, and digits

**Security Notes**:
- It uses `System.Random`, so the result can be predicted
- Do not use it for passwords, session tokens, API keys, or reset codes. Use `System.Security.Cryptography.RandomNumberGenerator` instead

**Examples**:

```csharp
// A unique-looking name for a test file
string fileName = $"test-{CryptoHelper.GenerateRandomString(8)}.txt";

// A secret: use RandomNumberGenerator from .NET
string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
```

### JsonHelper

Provides safe and reliable JSON serialization and deserialization with comprehensive error handling.

#### Key Features

- **Safe Operations**: All methods handle exceptions gracefully
- **Null Handling**: Proper null value processing
- **Pretty Printing**: Human-readable JSON formatting
- **Fallback Values**: Default values for failed operations

#### Methods

##### SafeSerialize

```csharp
public static string SafeSerialize<T>(T obj)
```

**Purpose**: Safely serializes an object to JSON string with comprehensive error handling.

**Parameters**:
- `obj`: The object to serialize

**Returns**: JSON string or empty object "{}" if serialization fails

**Error Handling**:
- `ArgumentNullException`: Returns "{}"
- `JsonException`: Returns "{}"
- `NotSupportedException`: Returns "{}"
- All other exceptions: Returns "{}"

**Examples**:

```csharp
// Basic usage
var user = new User { Name = "John", Age = 30 };
string json = JsonHelper.SafeSerialize(user);
Console.WriteLine(json); // {"Name":"John","Age":30}

// Handling null objects
User? nullUser = null;
string nullJson = JsonHelper.SafeSerialize(nullUser);
Console.WriteLine(nullJson); // {}

// In a logging system
public class JsonLogger
{
    public void LogEvent(string eventName, object data)
    {
        var logEntry = new
        {
            Timestamp = DateTime.UtcNow,
            Event = eventName,
            Data = data
        };
        
        string json = JsonHelper.SafeSerialize(logEntry);
        Console.WriteLine($"Event: {json}");
    }
}
```

##### SafeDeserialize

```csharp
public static T? SafeDeserialize<T>(string json)
```

**Purpose**: Safely deserializes JSON string to object with fallback to default value.

**Parameters**:
- `json`: The JSON string to deserialize

**Returns**: Deserialized object or default(T) if deserialization fails

**Error Handling**:
- `ArgumentNullException`: Returns default(T)
- `JsonException`: Returns default(T)
- `NotSupportedException`: Returns default(T)
- Invalid JSON format: Returns default(T)

**Examples**:

```csharp
// Basic usage
string json = "{\"Name\":\"Jane\",\"Age\":25}";
User? user = JsonHelper.SafeDeserialize<User>(json);
Console.WriteLine(user?.Name); // Jane

// Handling invalid JSON
string invalidJson = "{invalid json}";
User? defaultUser = JsonHelper.SafeDeserialize<User>(invalidJson);
Console.WriteLine(defaultUser == null); // True

// In a configuration loader
public class ConfigurationManager
{
    public T LoadConfiguration<T>(string filePath) where T : new()
    {
        string json = File.ReadAllText(filePath);
        T? config = JsonHelper.SafeDeserialize<T>(json);
        return config ?? new T();
    }
}
```

##### PrettyPrint

```csharp
public static string PrettyPrint(string json)
```

**Purpose**: Formats JSON string with proper indentation for human readability.

**Parameters**:
- `json`: The JSON string to format

**Returns**: Pretty-printed JSON string or original JSON if formatting fails

**Examples**:

```csharp
// Basic usage
string compactJson = "{\"Name\":\"John\",\"Age\":30,\"Active\":true}";
string prettyJson = JsonHelper.PrettyPrint(compactJson);
/* Output:
{
  "Name": "John",
  "Age": 30,
  "Active": true
}
*/

// In a configuration exporter
public class ConfigurationExporter
{
    public void ExportConfiguration<T>(T config, string filePath)
    {
        string json = JsonHelper.SafeSerialize(config);
        string prettyJson = JsonHelper.PrettyPrint(json);
        
        File.WriteAllText(filePath, prettyJson);
        Console.WriteLine($"Configuration exported to {filePath}");
    }
}
```

#### Advanced Usage Patterns

##### Robust API Client

```csharp
public class RobustApiClient
{
    private readonly HttpClient _httpClient;
    
    public RobustApiClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }
    
    public async Task<T?> GetAsync<T>(string endpoint, CancellationToken cancellationToken = default)
    {
        try
        {
            HttpResponseMessage response = await _httpClient.GetAsync(endpoint, cancellationToken);
            response.EnsureSuccessStatusCode();
            
            string json = await response.Content.ReadAsStringAsync(cancellationToken);
            return JsonHelper.SafeDeserialize<T>(json);
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine($"Request to {endpoint} was cancelled");
            return default;
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"HTTP request failed: {ex.Message}");
            return default;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Unexpected error: {ex.Message}");
            return default;
        }
    }
    
    public async Task<bool> PostAsync<T>(string endpoint, T data, CancellationToken cancellationToken = default)
    {
        try
        {
            string json = JsonHelper.SafeSerialize(data);
            StringContent content = new StringContent(json, Encoding.UTF8, "application/json");
            
            HttpResponseMessage response = await _httpClient.PostAsync(endpoint, content, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"POST request failed: {ex.Message}");
            return false;
        }
    }
    
    public void LogApiCall<T>(string method, string endpoint, T? data = default, Exception? exception = null)
    {
        var logEntry = new
        {
            Timestamp = DateTime.UtcNow,
            Method = method,
            Endpoint = endpoint,
            Data = data,
            Exception = exception?.ToString(),
            Success = exception == null
        };
        
        string json = JsonHelper.SafeSerialize(logEntry);
        string prettyJson = JsonHelper.PrettyPrint(json);
        
        Console.WriteLine($"API Call:\n{prettyJson}");
    }
}
```

##### Configuration Management

```csharp
public class AdvancedConfigurationManager
{
    private readonly string _configPath;
    private Dictionary<string, object> _settings;
    private readonly object _lock = new object();
    
    public AdvancedConfigurationManager(string configPath)
    {
        _configPath = configPath;
        LoadConfiguration();
    }
    
    private void LoadConfiguration()
    {
        lock (_lock)
        {
            if (!File.Exists(_configPath))
            {
                CreateDefaultConfiguration();
                return;
            }
            
            try
            {
                string json = File.ReadAllText(_configPath);
                _settings = JsonHelper.SafeDeserialize<Dictionary<string, object>>(json) 
                          ?? new Dictionary<string, object>();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to load configuration: {ex.Message}");
                _settings = new Dictionary<string, object>();
            }
        }
    }
    
    private void CreateDefaultConfiguration()
    {
        _settings = new Dictionary<string, object>
        {
            ["Database"] = new { ConnectionString = "", Timeout = 30, EnableRetry = true },
            ["Logging"] = new { Level = "Information", File = "app.log", MaxFileSize = 10485760 },
            ["Features"] = new { EnableCaching = true, EnableMetrics = false, EnableTracing = true },
            ["Security"] = new { JwtSecret = "", TokenExpiryMinutes = 60, EnableEncryption = true }
        };
        
        SaveConfiguration();
    }
    
    public T GetSetting<T>(string key, T defaultValue = default)
    {
        lock (_lock)
        {
            if (!_settings.TryGetValue(key, out var value))
            {
                return defaultValue;
            }
            
            try
            {
                string json = JsonHelper.SafeSerialize(value);
                return JsonHelper.SafeDeserialize<T>(json) ?? defaultValue;
            }
            catch
            {
                return defaultValue;
            }
        }
    }
    
    public void SetSetting<T>(string key, T value)
    {
        lock (_lock)
        {
            _settings[key] = value;
            SaveConfiguration();
        }
    }
    
    private void SaveConfiguration()
    {
        try
        {
            string json = JsonHelper.SafeSerialize(_settings);
            string prettyJson = JsonHelper.PrettyPrint(json);
            File.WriteAllText(_configPath, prettyJson);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to save configuration: {ex.Message}");
        }
    }
    
    public void ExportConfiguration(string exportPath)
    {
        lock (_lock)
        {
            string json = JsonHelper.SafeSerialize(_settings);
            string prettyJson = JsonHelper.PrettyPrint(json);
            
            try
            {
                File.WriteAllText(exportPath, prettyJson);
                Console.WriteLine($"Configuration exported to {exportPath}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to export configuration: {ex.Message}");
            }
        }
    }
    
    public void ResetToDefaults()
    {
        lock (_lock)
        {
            CreateDefaultConfiguration();
        }
    }
}
```

### AsyncHelper

Runs async code from sync code without deadlocks. Use it only where you cannot use `await`, such as in a synchronous framework.

#### Methods

##### RunSync

```csharp
public static T RunSync<T>(Func<Task<T>> func)
public static T RunSync<T>(Func<ValueTask<T>> func)
public static void RunSync(Func<ValueTask> func)
```

**Purpose**: Runs an async function and blocks until it completes. Exceptions reach the caller.

**Examples**:

```csharp
public class SettingsReader
{
    public string Read(string path)
    {
        return AsyncHelper.RunSync(() => File.ReadAllTextAsync(path));
    }
}
```

### EnvironmentHelper

`EnvironmentHelper` is in the `PowerCSharp.Extensions.AspNetCore` package. See [EnvironmentHelper](PowerCSharp.Extensions.AspNetCore.md#environmenthelper).

## Performance Considerations

### CryptoHelper Performance

1. **Hash Caching**: Cache frequently computed hashes when appropriate
2. **Batch Operations**: Process multiple values in single operations
3. **Memory Management**: Clear sensitive data from memory when no longer needed
4. **Algorithm Selection**: Use appropriate algorithms for specific use cases

### JsonHelper Performance

1. **Reuse JsonSerializerOptions**: Create and reuse serializer options
2. **Stream Operations**: Use streams for large JSON documents
3. **Async Operations**: Use async versions for I/O-bound operations
4. **Object Pooling**: Consider object pooling for frequent serialization

## Security Best Practices

### Cryptographic Security

1. **Use Strong Hashes**: Prefer SHA256 over MD5 for security applications
2. **Passwords**: Use a password hashing function such as PBKDF2, not SHA256 or MD5
3. **Key Management**: Never store cryptographic keys in source code
4. **Secure Random**: Use `RandomNumberGenerator` for secrets, not `GenerateRandomString`

### Data Protection

1. **Sensitive Data**: Avoid logging sensitive information
2. **Input Validation**: Validate all inputs before processing
3. **Error Handling**: Don't expose sensitive information in error messages
4. **Access Control**: Implement proper access controls for sensitive operations

## Best Practices

### Error Handling

1. **Graceful Degradation**: Provide fallbacks for failed operations
2. **Logging**: Log failures for debugging and monitoring
3. **User Feedback**: Provide meaningful error messages to users
4. **Recovery**: Implement recovery mechanisms where appropriate

### Resource Management

1. **Dispose Resources**: Properly dispose of IDisposable objects
2. **Memory Management**: Clear sensitive data from memory
3. **Thread Safety**: Use proper synchronization for shared resources
4. **Resource Monitoring**: Monitor resource usage and optimize accordingly

## Version History

### v0.1.0
- Initial release with CryptoHelper, JsonHelper, and EnvironmentHelper
- Comprehensive error handling and safety checks
- SHA256 and MD5 hashing
- Safe JSON serialization/deserialization
- Environment information access
- Performance-optimized implementations

## Future Enhancements

### Planned Helpers

- **CompressionHelper**: File compression and decompression utilities
- **EncryptionHelper**: Data encryption and decryption operations
- **CacheHelper**: Caching utilities and helpers
- **NetworkHelper**: Network-related utilities and helpers

### Planned Features

- **Async Operations**: Async versions of all helper methods
- **Streaming Support**: Stream-based operations for large data
- **Configuration Validation**: Built-in configuration validation
- **Performance Monitoring**: Enhanced performance monitoring capabilities

---

For more information, see:
- [PowerCSharp.Helpers README](../src/PowerCSharp.Helpers/README.md)
- [PowerCSharp.Core Documentation](PowerCSharp.Core.md)
- [Main PowerCSharp Documentation](../README.md)
