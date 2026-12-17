# Architecture

| Project | Contents | Depends on |
|---|---|---|
| `GameClear.Core` | Protection, grouping, cleanup, profiles, history, restore, settings, strings. No Windows calls. | nothing |
| `GameClear.Native` | P/Invoke: process information, signatures, services, windows, Restart Manager, shell | nothing |
| `GameClear.Infrastructure` | Windows implementations of the Core interfaces | Core, Native |
| `GameClear.App` | WPF interface (MVVM), tray, shortcuts | all of the above |

Objects are wired by hand in `MainViewModel`; a container would add a dependency for little benefit.

## Discovery

`NtQuerySystemInformation` lists every process, with memory and CPU times, in one call. Path, owner,
criticality, protection level and signature are read once per process instance (PID and start time) and cached.

## Identity

An application is identified by its executable path, with version folders and Store package versions
removed, so selections survive updates. Helper processes join their parent when they have the same publisher
and live below its folder. Folders named `steamapps` or `games` are never merged into a launcher.

## Data

JSON files in `%LOCALAPPDATA%\GameClear\`, written to a temporary file and then moved into place.
A damaged file is renamed to `*.corrupt` and defaults are used. History holds at most 100 entries.
An unexpected error is written to `crash.log` there. `GAMECLEAR_DATA` overrides the folder.

## Tests

A small runner in `tests/GameClear.UnitTests/Harness.cs` avoids test packages. Unit tests use an in-memory
machine. Integration tests use `GameClear.TestApp` and restrict discovery to the processes they started.
