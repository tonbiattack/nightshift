# Nightshift

Keep your Windows PC awake overnight for long-running AI agents, while letting the display turn off after 10 seconds. Restore your original power plan when you're back.

Windows PCで長時間動作するAIエージェントを稼働させたまま、ディスプレイだけを短時間で消灯し、朝は元の電源設定に戻すツールです。

> Status: MVP (Windows 11 x64 / .NET 10 LTS / WinForms tray + CLI). See [実機検証結果](docs/verification.md) and [仕様書](docs/spec.md).

## Features

- One-click toggle from the Windows notification area (left click: Night ⇄ Normal).
- Right-click menu: 夜間モード / 通常モード / 画面を一時表示 (Ctrl+Alt+N) / 復旧 / 終了.
- Night mode: display idle timeout of 10 seconds and automatic idle sleep disabled while plugged in. While night mode is active, the display stays on while you are operating the PC and is turned off again after 10 seconds without input (for example if the display was woken by a notification or an application). Press `Ctrl+Alt+N` (or use the tray menu) to temporarily wake the display for 15 seconds. Only a fresh duplicate of the active plan is changed; the original plan is never rewritten.
- Normal mode: restore the original plan by GUID and delete only the Nightshift-owned night plan.
- Safe recovery after app crashes or interrupted operations (state file in `%LOCALAPPDATA%\Nightshift\session.json`, old `NIGHTSHIFT_STATE_FILE` override still supported for tests).
- Local-only operation, no agent integration or cloud account required.
- English/Japanese tray labels with a single string table (`src/Nightshift.App/Strings.cs`).

Nightshift does not bypass organizational power policies, prevent manual shutdown, or guarantee uninterrupted agent execution.

## Download / Build

Requires Windows 11 x64 and (only for building) .NET SDK 10.

```powershell
dotnet build Nightshift.slnx
dotnet test tests/Nightshift.Core.Tests/Nightshift.Core.Tests.csproj
dotnet publish src/Nightshift.App/Nightshift.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/win-x64
dotnet publish src/Nightshift.Cli/Nightshift.Cli.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/win-x64
```

The CI workflow builds, tests, and uploads `nightshift-win-x64.zip`. Pushing a `v*` tag creates a GitHub Release with the same zip. The zip contains two self-contained executables: `Nightshift.exe` (tray app) and `Nightshift.Cli.exe` (UI-less harness).

### Install (portable)

1. Extract `nightshift-win-x64.zip` to a folder you control (for example `%LOCALAPPDATA%\Programs\Nightshift`).
2. Run `Nightshift.exe`. No installer or administrator rights are required; the app runs with `asInvoker`.
3. Optional: create a Start Menu shortcut to `Nightshift.exe`. Do not add it to automatic startup unless you want it to run at logon.

### Run

- Tray app: left click the icon to toggle, right click for 夜間モード / 通常モード / 画面を一時表示 (Ctrl+Alt+N) / 復旧 / 終了. During night mode the display stays off while the PC is operated; use `Ctrl+Alt+N` to wake it temporarily (15 seconds).
- CLI (no UI): `Nightshift.Cli.exe status|enable|disable|recover [--json]`. Exit codes: `0` success/normal-night, `1` failure or recovery required, `2` argument error.

### Exit / Uninstall

- Choose 終了 from the tray menu. It tries to restore normal mode first; if that fails it asks whether to keep the recovery record.
- Uninstall: delete the extracted folder and `%LOCALAPPDATA%\Nightshift\` (state file). No registry entries are created.

## 復旧手順 (Recovery)

Nightshift keeps a recovery record at `%LOCALAPPDATA%\Nightshift\session.json` (schema: original plan GUID, owned night plan GUID, phase). The tray app checks it at startup and offers recovery. You can also recover from the tray menu or with:

```powershell
Nightshift.Cli.exe status
Nightshift.Cli.exe recover
```

### Manual recovery when the app cannot start

1. List plans and check which one is active:

   ```powershell
   powercfg /list
   powercfg /getactivescheme
   ```

2. If the active plan is the Nightshift night plan (friendly name `Nightshift Night`, GUID recorded in `session.json` as `nightPlanId`), activate only the original plan recorded as `originalPlanId` — never a guessed GUID:

   ```powershell
   powercfg /setactive <originalPlanId from session.json>
   powercfg /getactivescheme
   ```

3. Only after the original plan is confirmed active, delete the Nightshift-owned plan by its recorded GUID:

   ```powershell
   powercfg /delete <nightPlanId from session.json>
   ```

4. Delete the recovery record after confirming the original plan is active:

   ```powershell
   Remove-Item "$env:LOCALAPPDATA\Nightshift\session.json"
   ```

The CLI and the tray app never delete or switch to a plan that is not their own; do not delete unknown schemes.

## Limitations / 未検証環境

- Verified on: Windows 11 Pro 10.0.26300 (Japanese locale), standard user (not administrator), AC power, S3 standby firmware. See [docs/verification.md](docs/verification.md) for measured results and scripts.
- Not verified / unsupported: Modern Standby (S0 low power idle) devices, battery-only behavior (Night mode is only guaranteed on AC), lock screen / policy timeouts that may override the display timeout, other localized Windows versions, Windows on ARM.
- Organizational power policies, lock screen timers, apps holding display power requests, manual sleep/cover close/shutdown, and Windows Update restarts can change actual behavior; Nightshift does not bypass them. Use `powercfg /a` and `powercfg /requests` to inspect the machine.
- Agent processes are not started, stopped, or monitored.

## Development docs

- [Requirements and technical specification (Japanese)](docs/spec.md)
- [Real-machine verification results and procedures](docs/verification.md)
- [CLI E2E script](scripts/e2e-cli.md)
- [Development issues](https://github.com/tonbiattack/nightshift/issues)

## License

MIT. See [LICENSE](LICENSE).
