## Agent skills

### Issue tracker

Issues and specs are tracked as markdown files under `.scratch/<feature-slug>/`. See `docs/agents/issue-tracker.md`.

### Triage labels

Canonical role names double as the label strings: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context layout: `GLOSSARY.md` + `docs/adr/` at the repo root. See `docs/agents/domain.md`.

### Build & verification

Windows-only (`net8.0-windows10.0.22621.0`, WPF). `CBHK.sln` also pulls two projects from sibling repos that must exist next to this checkout: `..\MinecraftLanguageModelLibrary` and `..\MinecraftLanguageServer`.

Build with Visual Studio MSBuild, **not** `dotnet build`: `CBHK\CBHK.csproj:210` declares a COM reference (`IWshRuntimeLibrary`) and .NET Core MSBuild rejects it with `MSB4803`.

```
"<VS install>\MSBuild\Current\Bin\MSBuild.exe" CBHK.sln /nologo /v:m
```

On this machine: `D:\VisualStudioProject2026\MSBuild\Current\Bin\MSBuild.exe` (not on PATH). `CBHK-Updater` builds separately from `CBHK-Updater\CBHK-Updater.sln`.

No test framework and no CI: verification means a clean build plus a manual run of the affected tool — never claim "tests pass". Coding style is governed by `.editorconfig`.

Use PowerShell 7 from the repository root for local verification.

```powershell
pwsh -File CBHK.Probe/check-env.ps1
pwsh -File CBHK.Probe/regress.ps1 -Mode Quick
pwsh -File CBHK.Probe/regress.ps1 -Mode Full
```

Both modes rebuild with VS MSBuild by default. Supply `-MSBuildPath` to override discovery or `-SkipBuild` to reuse a verified build. Quick covers written books, governance and selected mcdoc cases. Full runs all registered cases and the sync, parse and caret gates. Inspect `.probe-tmp/regress/<timestamp>/results.csv` and the individual logs. Exit 0 means success, 1 means a failed check or build, and 2 means missing prerequisites or invalid options. Keep release-only resources outside Git and report missing fixtures separately.

Read `WrittenBookDesign.md` and ADRs 0004 and 0005 before changing editing or index lifetime. Use local patches on large source files. Exercise the affected WPF windows interactively, including theme changes, menus, split views and close handling where applicable.

### GitCommitGraph

The Git commit-graph control lives in `CBHK/GitCommitGraph/` (compiled into CBHK), with the bundled portable MinGit. Only the control implementation is kept in this repo — no standalone `.sln` or Demo/Verify projects. Before changing it, read the root constraint doc `GitCommitGraph.md`.
