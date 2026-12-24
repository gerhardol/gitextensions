# CLAUDE.md

Coding, testing, commit and translation rules live in [.github/copilot-instructions.md](.github/copilot-instructions.md). Follow them. This file adds what was learned while fixing UI bugs in this checkout.

## Build and run

- Build: `dotnet build src\app\GitExtensions\GitExtensions.csproj -c Debug -v q`. Output goes to `artifacts\Debug\bin\GitExtensions\net11.0-windows\GitExtensions.exe`.
- Close every Git Extensions instance started from `artifacts\` before building; they lock the output files. The installed copy under `C:\Program Files\GitExtensions` is a different build: leave it alone, and don't mistake it for the branch build when checking which version the user ran.
- Launch on a repository: `GitExtensions.exe browse <repo path>`.
- The app runs with `HighDpiMode.SystemAware` (`Program.cs`). The user's display is at 200% (192 DPI), and most layout bugs only show there.
- Python is not installed. Use PowerShell or the Bash tool for scripting.

## Verify UI fixes in the running app

Tests passing is not enough for layout bugs: a test-only fix once passed while the real gap was still there. Before reporting a UI fix as done, build, launch, and check it in the app:

- [eng/Inspect-RunningApp.ps1](eng/Inspect-RunningApp.ps1) lists live controls by WinForms `Name` with screen bounds, clicks without moving the user's cursor, and takes (cropped) screenshots to look at with the Read tool. Run it with `powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\Inspect-RunningApp.ps1 ...`. Coordinates are physical pixels.
- Compare a control's bounds with its parent's. A gap or overflow shows up as a child not reaching its container's edge. Unnamed containers such as `SplitterPanel` match `-List '^$'`.
- Do not use UI Automation (`System.Windows.Automation`, tree walks, `FindAll`) on the main window: it builds accessibility objects for every revision grid row and hangs the app. If a click reports a `Ghost` window class, the app has stopped responding.
- `Stop-Process -Force` exits without saving settings. Use it on your own instances to keep a stale saved state for reproducing a bug; a normal close writes the current layout back.

## Persisted layout state is a common cause

Before changing layout code, check whether saved state explains the bug:

- `%LOCALAPPDATA%\GitExtensions\WindowPositions.xml`: size and position per form, restored by `GitExtensionsForm.RestorePosition()`. A dialog that once opened too wide stays too wide after the code is fixed.
- `%APPDATA%\GitExtensions\GitExtensions\GitExtensions.settings`: splitter distances and collapsed panels, saved by `SplitterManager` under keys like `FormBrowse.revisionDiff.LeftSplitContainer_Panel2Collapsed`. Restored state can contradict the current settings (for example the output history shown as a tab while a panel reserved for it is restored as expanded).
- Git Extensions rewrites both files whenever a dialog or form closes. Close all instances before editing them by hand, and keep a backup.

## UI integration tests

- Project: `tests\app\IntegrationTests\UI.IntegrationTests`. Run a subset with `--filter "FullyQualifiedName~<Type>"`. The form test classes (`FormBrowseTests`, `FormCommitTests`, ...) take more than 10 minutes, so run them in the background.
- Tests run DPI-unaware unless the test calls `Application.SetHighDpiMode(HighDpiMode.SystemAware)` before creating any window. Use that (in a run of that test alone) to reproduce 192 DPI sizes.
- Tests can read the user's real settings files (`WindowPositions.xml` was applied to a dialog in a test). Replace `IWindowPositionManager` through `GetGitExtensionsFormTestAccessor()` to keep a form at its default size.
- For a quick diagnosis, a throwaway test that hosts a control or opens a form and prints `Bounds`/`PreferredSize` at each step works well. Delete it afterwards.
