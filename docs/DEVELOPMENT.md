# Develop Veylo

You need Windows and the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). Clone the repository, then start Veylo with sample data:

```powershell
dotnet run --project src/Veylo.Desktop -- --demo
```

Add `--slow-clock` after `--demo` to see the notice about a wrong clock. Leave out `-- --demo` to sign in to an account. Build and test everything with:

```powershell
dotnet build
```

```powershell
dotnet test
```

[extension/README.md](../extension/README.md#build) says how to build the browser extension, which needs Node.js 24 and pnpm.

## Publish

A Native AOT publish also needs PowerShell 7 and the Visual C++ build tools with their CMake:

```powershell
dotnet publish src/Veylo.Desktop -c Release -r win-x64
```

The first publish downloads the source of [ZXing-C++](https://github.com/zxing-cpp/zxing-cpp), checks its SHA-256 and builds it into `artifacts/native`. Add `-p:StackTraceSupport=true` to keep managed stack traces for diagnosis.

To make the same files as a release (the installer only with [Inno Setup 6](https://jrsoftware.org/isinfo.php)):

```powershell
./eng/publish.ps1 -Version 0.0.0-dev
```

## Project layout

| Folder | Contents |
| --- | --- |
| `src/Veylo` | The app: pages, view models, sessions, search, tray, texts and sample data |
| `src/Veylo.Desktop` | The executable, and what needs Windows: the registry, DPAPI, Windows Hello, screen capture, SSH |
| `src/Veylo.Crypto` | Keys, encrypted values, one-time codes and the generators |
| `src/Veylo.Vault` | Server API, vault data, saved accounts and settings, Watchtower |
| `src/Veylo.Bridge`, `src/Veylo.BrowserHost` | The connection to the browser extension and its native-messaging host |
| `extension` | The browser extension (TypeScript, WXT and Solid) |
| `tests` | Tests of the app, its headless UI and the libraries, and a Native AOT check |
| `eng` | Publishing, the installer and measuring tools |

## Continuous integration

[`ci.yml`](../.github/workflows/ci.yml) builds, tests and publishes every change to more than documentation, and tries the installer. [`release.yml`](../.github/workflows/release.yml) runs the same checks for a tag such as `v1.2.3` on `main` and prepares a **draft** release. The version comes from the tag; raise the one in `Directory.Build.props` with it.
