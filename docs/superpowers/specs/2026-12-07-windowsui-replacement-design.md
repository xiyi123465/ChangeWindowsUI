# WindowsUI Replacement Design

## Objective

Replace the primary Windows interaction surfaces with a macOS-inspired shell while
retaining Explorer as the underlying desktop. The shell is an opt-in overlay that
can always be paused and restored.

## Architecture

The application uses two cooperating per-user processes:

- `ChangeWindowsUI` owns WinUI utility surfaces and locally composed Shell surfaces.
- `ChangeWindowsUI.Broker` owns native window discovery, UI Automation menu access,
  workspace transactions, and reversible system state changes.

The processes communicate over a current-user-only named pipe using framed,
versioned JSON messages. The UI never calls taskbar mutation APIs directly.

## Surfaces

- A primary-monitor menu bar mirrors the foreground application's accessible menus
  and falls back to application identity when menus are unavailable.
- The bottom Dock retains launch, activation, cycling, pinning, and drag ordering.
- Application-owned workspaces minimize and restore only windows that the shell
  changed, across all displays.
- Mission Control presents DWM thumbnails for all managed windows.
- Settings, the app picker, and startup onboarding remain WinUI surfaces.

## Safety

The first run is preview-only. Taskbar and desktop-icon changes happen only after
confirmation. Native state is journaled before mutation and restored when the UI
disconnects, the user pauses the shell, or the application exits.

## Explicit Exclusions

- No Explorer injection or replacement.
- No undocumented virtual-desktop COM interfaces.
- No secondary-monitor shell surfaces.
- No guarantee that every third-party application exposes a complete menu tree.
- No x86 or ARM64 production artifact in the first release.
