## Agent skills

### Issue tracker

Issues and specs are tracked as markdown files under `.scratch/<feature-slug>/`. See `docs/agents/issue-tracker.md`.

### Triage labels

Canonical role names double as the label strings: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context layout: `GLOSSARY.md` + `docs/adr/` at the repo root. See `docs/agents/domain.md`.

### Build & verification

Windows-only (`net8.0-windows10.0.22621.0`, WPF). `CBHK.sln` also pulls two projects from sibling repos that must exist next to this checkout: `..\MinecraftLanguageModelLibrary` and `..\MinecraftLanguageServer`.

Build with Visual Studio MSBuild, **not** `dotnet build`: `CBHK\cbhk.csproj:210` declares a COM reference (`IWshRuntimeLibrary`) and .NET Core MSBuild rejects it with `MSB4803`.

```
"<VS install>\MSBuild\Current\Bin\MSBuild.exe" CBHK.sln /nologo /v:m
```

On this machine: `D:\VisualStudioProject2026\MSBuild\Current\Bin\MSBuild.exe` (not on PATH). `CBHK-Updater` builds separately from `CBHK-Updater\CBHK-Updater.sln`.

No test framework and no CI: verification means a clean build plus a manual run of the affected tool — never claim "tests pass". Coding style is governed by `.editorconfig`.
