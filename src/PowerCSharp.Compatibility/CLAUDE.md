# CLAUDE.md — PowerCSharp.Compatibility

> Scope: this project only. Read alongside the root `CLAUDE.md`.

## Sensitivity level: high — actively used in production

Confirmed with the maintainer: this package is **actively depended on by real .NET Framework
consumers**, not a legacy shim kept for completeness. Treat every change as if it ships to
production the moment it's merged. This is the opposite default from "legacy code you can
modernize freely" — the constraint here is backward compatibility, not code quality improvement.

## 1. What Makes This Package Different From the Rest of the Repo

- **Target frameworks:** `net48;net462;net472` only — no `net8.0`, no `netstandard2.0`. This is
  the *only* package in the repo that does not multi-target `netstandard2.0` or `net8.0`.
  (`PowerCSharp.Compatibility.csproj`.)
- **`LangVersion` is pinned to `11.0`**, not `latest` — an explicit override of the repo-wide
  default set in `Directory.Build.props`. Do not "fix" this to match the rest of the repo; it is
  pinned because the target frameworks and consuming apps constrain available language features.
  If a change requires a newer C# feature, that is a signal the change may not belong in this
  package.
- **References classic ASP.NET, not ASP.NET Core:** `System.Web` and `Microsoft.CSharp` are
  referenced per-TFM (`net48`, `net462`, `net472` conditional `ItemGroup`s). `HttpRequestBase` /
  `HttpRequestExtensions` in this package operate against System.Web types
  (`Http/HttpRequestBaseExtensions.cs`), which have no equivalent in, and must never be confused
  with, the ASP.NET Core `HttpRequest` extensions in `PowerCSharp.Extensions.AspNetCore`.
- **Own version family:** `PowerCSharpCompatibilityVersion`, bumped by manual edit to
  `Directory.Build.props` (not currently wired to the `workflow_dispatch` `package_family` choices
  the way `core`/`features`/`cache` are — see Section 3 before assuming otherwise).
- **Package dependencies are deliberately narrow and framework-appropriate**: `System.Text.Json`
  (for `net48`/`net462`/`net472`, where `System.Text.Json` isn't part of the framework), the
  `System.Net.Http` 4.3.4 back-compat package, and `Microsoft.CSharp` for dynamic support. Do not
  add a dependency here that assumes a modern BCL surface is present.

## 2. Where the Tests Run

- The package is in `PowerCSharp.sln`, so CI builds it on every pull request, and the release jobs
  pack and publish it with the other packages.
- `PowerCSharp.Compatibility.Extensions.Tests` is **only** in `PowerCSharp-Compatibility.sln`. The
  `windows-tests` job in `.github/workflows/ci-cd.yml` runs it on `net48` and `net8.0`. The Ubuntu
  job does not, and packing waits for both jobs.
- **Practical consequence:** a green run of `PowerCSharp.sln` says nothing about these tests. If you
  modify this package, run them on Windows, or check the `Windows Tests` job of the pull request:
  ```bash
  dotnet test PowerCSharp-Compatibility.sln --configuration Release
  ```
- No test runs on `net462` or `net472`. CI only builds them. Say so as a `<risk>` (root `CLAUDE.md`)
  when a change can behave differently there.

## 3. Versioning

`PowerCSharpCompatibilityVersion` in `Directory.Build.props` is edited by hand; it is **not** one
of the `core` / `features` / `cache` choices in the `ci-cd.yml` `workflow_dispatch` input today. If
you're asked to release a Compatibility change, confirm with the maintainer whether to extend the
`workflow_dispatch` `package_family` list to include `compatibility`, or continue with the manual
edit + manual tag flow — do not assume either path silently.

## 4. Working in This Package

- Read `docs/PowerCSharp.Compatibility.md` for the documented public surface before adding to it.
- Any new extension method needs the "safe" null-handling style used elsewhere in the repo (see
  `Extensions/StringExtensions.cs` for the existing pattern in this package specifically).
- Do not introduce a dependency on any `net8.0`-only package or language feature — verify
  buildability against all three target frameworks (`net48`, `net462`, `net472`) before considering
  a change complete, using `PowerCSharp-Compatibility.sln` (Section 2).
