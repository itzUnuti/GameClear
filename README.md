# GameClear

A small, offline Windows application that closes the programs you choose before you start a game.
Tick what should **keep running**, press **Clean**, play, then restore your session.

It does not "boost" anything: no memory trimming, no service tweaking, no invented FPS numbers.
It closes applications and reports what Windows measured before and after.

![Dashboard](assets/screenshots/dashboard.png)

*Screenshots are rendered from the running application on a GitHub Actions Windows runner, so the listed programs are the runner's.*

## Features

- One entry per application, with its processes grouped and their CPU and memory added up
- Profiles (create, duplicate, rename, delete, JSON import and export, switch from the tray)
- Newly seen applications are **kept** until you untick them
- Graceful close only; a report of what closed, what did not and why
- Restore session: relaunches the programs that were closed
- Tray icon, global shortcuts, optional start with Windows, single instance
- English, French and Spanish, dark and light themes
- No telemetry, no network code, no third-party packages

| Applications | Settings |
|---|---|
| ![Applications](assets/screenshots/applications.png) | ![Settings](assets/screenshots/settings.png) |

## Installation

Requires Windows 10 or 11, x64. There is no installer and administrator rights are not needed.

| File | Use it if |
|---|---|
| `GameClear-portable-win-x64.exe` | You want one file that just runs (about 140 MB) |
| `GameClear-framework-dependent-win-x64.exe` | You have the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (about 0.4 MB) |

Get them from the latest successful run of the **build** workflow (Actions tab, artifact `GameClear-win-x64`,
GitHub sign-in required), or build them yourself. `SHA256SUMS.txt` contains the checksums.
The executables are not code-signed, so SmartScreen may warn on first launch.

## Usage

1. Start GameClear.
2. Untick the applications you want closed. A lock means GameClear will never close it; hover it to see why.
3. Press **Clean** and confirm the list.
4. Play. Afterwards, press **Restore session**.

Closing the window keeps GameClear in the tray. Use **Exit** in the tray menu to quit.

### What "Clean" does to each application

1. Checks again that each process is the same instance and is still not protected.
2. Sends its windows a normal close request, as the close button would.
3. If a window stays open (for example a "save changes?" prompt), it stops there and reports **Needs your attention**.
4. If no window is left but the program still runs (typical of tray programs), it asks it to exit through the
   Windows Restart Manager, **without** the force flag. Some programs refuse; they are reported, not killed.

**Force close** exists only as a manual button on one application, after a data-loss warning.

## Keyboard shortcuts

| Default | Action | Enabled by default |
|---|---|---|
| Ctrl+Alt+G | Open GameClear | yes |
| Ctrl+Alt+C | Clean | **no** |
| Ctrl+Alt+R | Restore session | yes |

All can be changed in Settings.

## How applications are classified

The protection layer takes no setting or profile as input, so configuration cannot weaken it.
If **any** process of an application matches, the whole application is locked.

| Protected | Signal used |
|---|---|
| GameClear itself | Process id, executable path |
| Anything that cannot be verified | Path, owner or process information not readable |
| Other users and sessions | Token owner SID, session id |
| Critical and protected processes | `IsProcessCritical`, process protection level |
| Services | Service Control Manager list (if unavailable, everything is locked) |
| Windows shell and components | Executable under the Windows folder, or published by "Microsoft Windows" |
| Tampered files | Authenticode digest mismatch or distrusted certificate |
| Security, anti-cheat, drivers and hardware, audio, VPN | Signer, publisher and product information against built-in lists |

Name lists only ever **add** protection. Unsigned programs are not locked for that reason alone, but are kept
until you untick them.

## Performance

Measured by `scripts/benchmark.ps1` in CI (Windows Server 2025 runner, 4 logical processors, about 154 processes).
A gaming PC will differ. Private working set is the figure Task Manager shows.

| Measure | Target | Portable | Framework-dependent |
|---|---|---|---|
| CPU in the tray, 6 min average | below 0.1 % | 0.037 % | 0.036 % |
| Private memory in the tray | below 40 MB | 12 MB | 11 MB |
| Private memory, window open | below 100 MB | 51 MB | 49 MB |
| Time to main window, 5 launches | below 1 s | 481 to 544 ms | 444 to 471 ms |
| CPU, window open, 2 s refresh | none set | 0.70 % | 0.67 % |

Total working set, which also counts shared system libraries, is higher than the private figures.
Executables are not compressed: compression made the file smaller but used noticeably more memory.

## Known limitations

- The interface has been checked through screenshots and the engine through automated tests. Tray menu, shortcuts,
  dialogs and theme switching have no automated test.
- Tested by CI on Windows Server 2025, not on Windows 10 or 11 hardware.
- The protection lists cannot name every vendor. Look at the confirmation list before your first cleanup.
- Vendor rules are broad on purpose: for instance every program signed by NVIDIA, Intel or Logitech is locked,
  including their optional companion apps.
- Signatures are checked offline, without revocation lookups. Catalog-signed files outside Windows show as unsigned.
- Process starts are detected by periodic scans (every 2 s with the window open, every 120 s in the tray), not by events.
- Restore relaunches executables without arguments. Unsaved work and window state do not return. Microsoft Store
  apps may fail to relaunch, and so can an app that updated itself into a new folder.
- Programs running as administrator are locked, because an ordinary process cannot inspect them.
- Restart Manager and close requests are polite: an application may refuse, or hide to the tray and stay there.

## Build

Requires the .NET 10 SDK on Windows.

```powershell
./build.ps1      # build and run all tests
./publish.ps1    # both executables and SHA-256 sums in artifacts/
```

The integration tests only close a small test program that they start themselves.
See [docs/architecture.md](docs/architecture.md) for the layout.

## Contributing and license

See [CONTRIBUTING.md](CONTRIBUTING.md) and [SECURITY.md](SECURITY.md). Released under the [MIT License](LICENSE).
