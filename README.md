# Veylo

A dense desktop view of vault entries: search and filter them, sort by any column, and mark a password as rotated. Built with [AwAUI](https://awaui.com) 0.3.24, its DataGrid and its MVVM package.

The entries are made-up sample data kept in memory. Veylo stores no passwords, encrypts nothing and saves nothing to disk.

## Requirements

- .NET 11 SDK
- For a NativeAOT publish on Windows: the Visual C++ build tools

## Commands

```powershell
dotnet build
```

```powershell
dotnet test
```

```powershell
dotnet run --project src/Veylo.Desktop
```

```powershell
dotnet publish src/Veylo.Desktop -c Release -r win-x64
```

## Layout

| Folder | Contents |
|---|---|
| `src/Veylo` | Page, view model, grid columns, data source |
| `src/Veylo.Desktop` | Desktop executable |
| `src/Veylo.Crypto` | Cryptography of the [port](docs/plans/triwarden-port.md), empty so far |
| `src/Veylo.Vault` | Server API and vault logic of the port, empty so far |
| `src/Veylo.Bridge` | Messages between the app and the browser host, empty so far |
| `src/Veylo.BrowserHost` | Native-messaging host for the browser extension, does nothing so far |
| `tests/Veylo.Tests` | View model tests and headless UI tests |
| `tests/Veylo.Crypto.Tests`, `tests/Veylo.Vault.Tests` | Tests of the two libraries |

## License

[GNU General Public License v3.0](LICENSE).
