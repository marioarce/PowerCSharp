using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Disk;

// Usage: <directory> <key prefix> <number of entries>
var options = Options.Create(new DiskCacheFeatureOptions
{
    DirectoryPath = args[0],
    EnableCrossProcessLocking = true,
    EnableBackgroundCleanup = false,
});

using var cache = new DiskCacheService(options, NullLogger<DiskCacheService>.Instance);

for (var i = 0; i < int.Parse(args[2]); i++)
{
    await cache.SetAsync($"{args[1]}-{i}", $"{args[1]}-value-{i}");

    // All workers also write this key, so that they compete for one file
    await cache.SetAsync("shared", $"{args[1]}-value-{i}");
}
