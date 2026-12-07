# WindowsUI Replacement Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development
> (recommended) or superpowers:executing-plans. Use checkbox syntax to track work.
>
> **Implementation status:** Implemented on `feature/windowsui-replacement`.
> DWM thumbnail hosts are created with deterministic metadata fallback cards when
> the destination composition cannot display source content.

**Goal:** Build a reversible, macOS-inspired Windows shell with a WinUI UI process and
a per-user native broker process.

**Architecture:** `ChangeWindowsUI` renders Shell surfaces and utility windows.
`ChangeWindowsUI.Broker` owns privileged native integration and communicates through a
versioned named-pipe protocol. `ChangeWindowsUI.Core` contains protocol contracts,
workspace planning, settings, and deterministic state machines.

**Tech Stack:** .NET 10, WinUI 3, Windows App SDK 2.7, Composition, Win32, DWM, UI
Automation, MSIX, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-07-windowsui-replacement-design.md`

## Global Constraints

- Support Windows 11 x64 only, minimum OS `10.0.22000.0`.
- Never inject into or replace Explorer.
- Keep the broker at current-user integrity and restrict its named pipe to the user SID.
- Run workspace and transaction tests before implementing each state change.
- A failed native operation must never prevent access to the restore path.
- Preserve existing Dock icon normalization and hover behavior.

---

### Task 1: Protocol and settings migration

**Files:** `ChangeWindowsUI.Core/Shell`, `ChangeWindowsUI.Core/Settings`,
`ChangeWindowsUI.Core.Tests`

**Interfaces:** Produce a versioned `BrokerEnvelope`, framed message codec,
`ShellSettings` schema version 2, and migration from existing `DockSettings`.

- [ ] Add failing tests for framing, fragmented messages, oversized frames, version
  mismatch, round trips, and Dock settings migration.
- [ ] Implement immutable contracts and an incremental frame decoder that rejects
  unsupported versions and frames larger than 1 MiB.
- [ ] Implement schema migration while preserving pinned apps, visual settings, startup,
  motion, and taskbar preferences.
- [ ] Run all Core tests and commit the protocol/migration slice.

### Task 2: Broker host and pipe client

**Files:** `ChangeWindowsUI.Broker`, `ChangeWindowsUI/Services`,
`ChangeWindowsUI.Core.Tests`

**Interfaces:** Produce `IShellBrokerClient.ConnectAsync`, request/response correlation,
event subscription, health checks, and `BrokerSession`.

- [ ] Add failing integration tests that spawn a real broker process and cover handshake,
  wrong protocol version, timeout, cancellation, duplicate broker, and disconnect.
- [ ] Implement a current-SID named-pipe host with request limits, JSON validation,
  heartbeat, structured logs, and idempotent shutdown.
- [ ] Implement the UI client with reconnect and a safe-mode result when no broker is
  available.
- [ ] Verify process cleanup after each test and commit.

### Task 3: Window catalog and workspace transactions

**Files:** `ChangeWindowsUI.Broker/Windows`,
`ChangeWindowsUI.Core/Workspaces`, corresponding test projects

**Interfaces:** Produce `WindowSnapshot`, `WorkspaceSwitchPlan`, and transactional
`SwitchWorkspaceAsync`, with epoch and cancellation support.

- [ ] Write failing tests for all-display capture, original minimized state, rapid
  switching, mid-transaction window closure, and inverse rollback.
- [ ] Move WinEventHook and window identity logic behind the broker boundary while
  preserving existing activation behavior.
- [ ] Implement shell-owned minimize/restore bookkeeping and workspace CRUD.
- [ ] Run broker and Core tests, then commit.

### Task 4: Menu mirroring and system restoration

**Files:** `ChangeWindowsUI.Broker/Automation`,
`ChangeWindowsUI.Broker/System`, corresponding tests

**Interfaces:** Produce `MenuSnapshot`, `InvokeMenuAsync`, and
`RestoreSystemAsync` with best-effort UIA fallback.

- [ ] Add failing tests for inaccessible UI Automation, timeout, process exit, taskbar
  API failure, interrupted recovery, and desktop-icon restoration.
- [ ] Run UI Automation on an MTA worker with bounded waits and no UI-thread blocking.
- [ ] Journal original taskbar/desktop state before changes and restore it on disconnect.
- [ ] Run integration tests and commit.

### Task 5: Shell menu bar and Dock

**Files:** `ChangeWindowsUI/Shell`, `ChangeWindowsUI/ViewModels`,
`ChangeWindowsUI/DockWindow.xaml*`

- [ ] Preserve current Dock interaction tests and add tests for single-icon magnification,
  fixed bounds, menu fallback, and reduced motion.
- [ ] Add `ShellCoordinator`, the top menu bar, system status area, and workspace switcher.
- [ ] Convert Dock visuals to stable composition containers with normalized icons and
  accessible names.
- [ ] Verify 100%, 150%, and 200% DPI screenshots, then commit.

### Task 6: Mission Control

**Files:** `ChangeWindowsUI/MissionControl`,
`ChangeWindowsUI/Interop/DwmThumbnailHost.cs`

- [ ] Add failing tests for thumbnail registration failures, handle cleanup, keyboard
  navigation, and workspace drag assignment.
- [ ] Implement the overview window, live DWM thumbnails, workspace CRUD, and fallback
  cards.
- [ ] Test protected windows, multiple displays, and Composition device recreation.
- [ ] Commit after all integration checks pass.

### Task 7: Safety UX and packaging

**Files:** `ChangeWindowsUI/App.xaml.cs`, `ChangeWindowsUI/Package.appxmanifest`,
`ChangeWindowsUI/Properties/PublishProfiles`

- [ ] Add preview-only onboarding, tray pause/restore, `--safe-mode`, diagnostics, and
  Explorer restart handling.
- [ ] Package the UI and broker executables in one MSIX and preserve the existing package
  identity for in-place upgrade.
- [ ] Run Core, broker integration, Shell smoke, DPI, crash recovery, and performance
  checks.
- [ ] Build Debug and unsigned Release x64 packages with zero warnings and errors.

## Acceptance

- Dock hover magnifies only the pointer-local band without moving or clipping unrelated
  icons.
- Workspace switching restores only windows minimized by the shell.
- Closing the UI or pausing the shell restores taskbar and desktop visibility.
- Menus fall back without blocking input.
- Mission Control displays live previews or deterministic fallback cards.
- The complete x64 worktree builds, tests, and packages successfully.
