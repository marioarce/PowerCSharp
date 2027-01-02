# CLAUDE.md — PowerCSharp.Feature.Cache.Disk

> Scope: this project only (`DiskCacheService`, `DiskCacheIndex`, `DiskCacheIndexEntry`,
> `DiskCacheBackgroundService`, `DiskCacheFeatureOptions`). Read alongside `src/Features/CLAUDE.md`
> and the root `CLAUDE.md`.

## Sensitivity level: high

This is the one package in the repository doing real cross-process concurrency control and
non-transactional file I/O. Bugs here are silent-corruption or silent-deadlock bugs, not
compile-time or even easily-reproducible-in-a-unit-test bugs. Any change to locking, atomic write
ordering, or index serialization needs a `<risk>` block in your response and a
run of the multi-process tests.

## 1. What This Package Actually Does (grounded in `DiskCacheService.cs`)

- Stores each cache value as its own JSON file under `_rootDirectory` (default
  `%TEMP%/powercsharp-disk-cache`, overridable via `DiskCacheFeatureOptions.DirectoryPath`), named
  by a hash of the key (`HashFileName`), plus a single `index.json` mapping keys → 
  `DiskCacheIndexEntry` (file path, created/last-accessed/expires timestamps).
- **In-process locking** is two-layered:
  - Per-key `SemaphoreSlim`s (`_keyLocks`) serialize the calls for the *same key within this
    process*. They can be held across an `await`.
  - `_storeLock` (a plain `object` + `lock`) guards the index, the index file, and every move or
    delete of a value file. All of that goes through `InStore(...)`, which is synchronous.
  - The order is always key semaphore first, then `InStore`. Never take a key semaphore inside
    `InStore`.
- **Cross-process locking** is opt-in via `DiskCacheFeatureOptions.EnableCrossProcessLocking`.
  `InStore` then also takes one named `Mutex` per root directory,
  `Global\PowerCSharp_DiskCache_{SHA-256 of the full path}`, and reads `index.json` again before it
  runs the action. If the option is `false`, there is no mutex and no reload, and processes that
  share a directory can overwrite each other.
  - With the option on, a value file is read completely inside the lock. Another process can replace
    it as soon as the lock is released.
- **Writes are atomic** at the OS level: value writes go to `<file>.<guid>.tmp` then `File.Move`
  (with overwrite) to the final path (never write-in-place); `SaveIndex()` follows the identical temp-then-move pattern for
  `index.json`. This is what makes a torn read of a `.json` value or of the index itself
  structurally impossible under normal OS semantics — do not "simplify" this back to a direct
  `File.WriteAllText` on the real path.
- **Eviction** is LRU by `LastAccessedUtc`, enforced in `EvictIfNeeded()` (inline, on every
  `SetAsync`) and `EvictToLimit()` (callable directly). **TTL** expiry is checked lazily on read
  (`IsExpired`) and swept proactively by `PurgeExpiredAsync`, invoked on a `System.Threading.Timer`
  when `EnableBackgroundCleanup` is `true` (constructor, `StartCleanupTimer`).
- `DiskCacheBackgroundService` (net8.0 only, `#if NET8_0_OR_GREATER`) is an `IHostedService`
  wrapper for host lifecycle logging only — the actual timer lives in `DiskCacheService` itself and
  runs on every target framework, including `netstandard2.0` hosts with no `IHostedService` concept.

## 2. Known Hazards — Do Not Touch Without Addressing These

1. **A mutex belongs to a thread.** Never `await` inside `InStore`, and never pass an `async` lambda
   to it. An `async` lambda that is passed as an `Action` is not awaited, so the lock would be
   released while the write is still running.
2. **The mutex name must be the same in every process.** `string.GetHashCode()` is different in each
   process, so the name uses SHA-256 of the full path. A change of the name separates old and new
   versions that run at the same time.
3. **The index must be reloaded inside the mutex before it is changed.** `SaveIndex()` writes the
   whole index, so a save from an old copy removes the entries of the other processes.
4. **The `GetOrCreateAsync` factory runs inside the per-key semaphore**, not inside the cross-process
   mutex. It runs once per process. Two processes can both run it for a cold key, and the last writer
   wins. Do not describe this method as preventing duplicate work between processes. It calls
   `SetCoreAsync`, because `SetAsync` would wait for the semaphore that it already holds.
5. **`Global\` mutex namespace requires appropriate OS privileges** in some locked-down Windows
   environments. On other platforms, .NET emulates named mutexes with files in the temp folder of the
   machine, so they do not work between containers or over a network share.
6. **A process can stop between the move of a value and the save of the index.** The value file is
   then complete, but the index does not have it or has the earlier timestamps. This is a cache miss
   or an older expiry, never a half-written file.
7. **`_keyLocks` keeps one semaphore for every key** until `Dispose()`.

## 3. If You Are Asked to Modify This Package

- Cross-process behavior needs a **multi-process** test. `DiskCacheMultiProcessTests` starts
  `tests/PowerCSharp.Feature.Cache.Disk.TestWorker` as separate processes on one directory. Extend
  it before you claim that a locking change works.
- Never remove the temp-file-then-move pattern for either cache value files or `index.json`.
- Keep the `EnableCrossProcessLocking` gate in `InStore` — some consumers deliberately run with it `false` for
  single-process performance.
- Call out any change to mutex lifetime, naming, or scope explicitly as `<risk>` per the root
  `CLAUDE.md` Section 5 — this is exactly the class of change that passes single-process unit tests
  while breaking multi-process production behavior.
