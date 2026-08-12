# Gemini Launcher

Gemini Launcher is a compact, native Windows launcher for starting Gemini CLI in a selected workspace with `--skip-trust`. It is an unpackaged x64 WPF application built on self-contained .NET 10; no separate runtime is required on the destination computer.

## Requirements

- Windows 10 or Windows 11, x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) 10.0.400 or a compatible later feature band to build
- Gemini CLI on the current user's `PATH` to use the launcher
- WiX Toolset 7.0.0 only when building the MSI (subject to the [WiX OSMF/EULA terms](https://docs.firegiant.com/wix/osmf/))

The repository pins SDK 10.0.400 in `global.json`. The application has no third-party runtime or styling dependencies.

## Build and run

From PowerShell in the repository root:

```powershell
$env:DOTNET_CLI_HOME = "$PWD\.dotnet-cli"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

dotnet restore .\GeminiLauncher.slnx
dotnet build .\GeminiLauncher.slnx -c Debug --no-restore
dotnet run --project .\src\GeminiLauncher\GeminiLauncher.csproj -c Debug --no-build
```

## Tests

The focused test executable has no test-framework package dependency, so it remains usable in offline or restricted build environments:

```powershell
dotnet build .\GeminiLauncher.slnx -c Release --no-restore
dotnet run --project .\tests\GeminiLauncher.Tests\GeminiLauncher.Tests.csproj -c Release --no-build
```

It covers Windows argument quoting, safe command construction, `.exe`/`.cmd`/`.bat` discovery and launch integration, workspace validation, protected and drive-root rejection, recent-workspace behavior, corrupt settings recovery, atomic settings round-trips, and HTTPS-only support URL validation.

## Publish

Conventional self-contained folder publish:

```powershell
dotnet publish .\src\GeminiLauncher\GeminiLauncher.csproj -p:PublishProfile=Folder
```

Output: `artifacts\folder\GeminiLauncher.exe` plus the self-contained runtime files. Keep the entire folder together.

Compressed self-contained single-file publish:

```powershell
dotnet publish .\src\GeminiLauncher\GeminiLauncher.csproj -p:PublishProfile=SingleFile
Copy-Item .\artifacts\single-file\GeminiLauncher.exe .\GeminiLauncher.exe -Force
```

The portable deliverable is the exact repository-root `GeminiLauncher.exe`. It runs without the `Configuration` directory; that directory is only an optional sidecar for IT support configuration.

## Optional IT support link

Create `Configuration\appsettings.json` next to the executable, or edit the source file before publishing:

```json
{
  "ItSupportUrl": "https://support.example.com/gemini"
}
```

Only an absolute HTTPS URL is accepted. Missing, malformed, HTTP, and file URLs are ignored safely.

## Local data

- Settings: `%LOCALAPPDATA%\GeminiLauncher\settings.json`
- Startup failure log: `%LOCALAPPDATA%\GeminiLauncher\startup.log`

Settings writes are atomic. Missing or malformed settings recover to an empty recent-workspaces list; no more than five entries are retained.

## MSI

WiX 7 requires an explicit EULA acceptance gesture. Review the [WiX OSMF/EULA terms](https://docs.firegiant.com/wix/osmf/) and confirm any applicable maintenance fee before running the acceptance command.

```powershell
dotnet tool install wix --version 7.0.0 --tool-path .\.tools
.\.tools\wix.exe eula accept wix7

New-Item -ItemType Directory -Force .\artifacts\installer | Out-Null
.\.tools\wix.exe build -acceptEula wix7 .\installer\Package.wxs -arch x64 -d ProductVersion=1.0.0 -d SourceRoot="$PWD" -o .\artifacts\installer\GeminiLauncher.msi
.\.tools\wix.exe msi validate .\artifacts\installer\GeminiLauncher.msi
```

Silent install and uninstall commands (run from an elevated PowerShell window):

```powershell
msiexec.exe /i .\artifacts\installer\GeminiLauncher.msi /qn /norestart /l*v .\artifacts\installer\install.log
msiexec.exe /x .\artifacts\installer\GeminiLauncher.msi /qn /norestart /l*v .\artifacts\installer\uninstall.log
```

The MSI is unsigned, installs under `%ProgramFiles%\Gemini Launcher`, creates a Start Menu shortcut with a cached multi-resolution icon, registers a direct Windows uninstall action, uses a stable upgrade code, blocks downgrades, and removes its application files, shortcut, and installation registry marker on uninstall.
