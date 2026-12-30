# Microsoft Store listing (English / en-US)

Copy these fields into Partner Center. Actual submission and publishing are handled by Muse.

## App name

Nightshift by tonbiattack

## Short description (max 256 characters)

A Windows tray app that sets the display idle timeout to 10 seconds in night mode, keeps the display on while you work, and restores your power plan on exit.

## Description (max 10,000 characters)

Nightshift is a Windows tray app for keeping long-running work going while letting the display turn off after 10 seconds.

When you enable night mode, Nightshift duplicates the current power plan and changes only the AC settings of the duplicate. It sets the display idle timeout to 10 seconds and disables idle sleep. The original power plan is not modified.

While night mode is active, Nightshift monitors input activity. The display stays on while you are using the PC, and turns off again after 10 seconds without input. If a notification or an app wakes the display, the same rule applies.

Press `Ctrl+Alt+N` or choose "Wake display" from the tray menu to keep the display on for 15 seconds. Returning to normal mode restores the original power plan by GUID and deletes only the night plan created by Nightshift.

Key features:

- Night mode: sets the display idle timeout to 10 seconds and disables idle sleep on AC power
- Keeps the display on while you work and turns it off after 10 seconds of inactivity
- Temporary wake: `Ctrl+Alt+N` or the tray menu keeps the display on for 15 seconds
- Normal mode: restores the original power plan and deletes only the plan created by Nightshift
- Crash recovery: records in-progress operations locally and offers recovery at startup or from the tray menu
- Local-only: no network communication, no account, no telemetry
- UI language: tray labels follow the Windows UI language (Japanese/English)

Nightshift does not bypass organizational power policies or prevent manual shutdown or sleep. It does not require administrator privileges.

The Microsoft Store version includes the tray app only. The CLI is distributed separately through GitHub Releases.

## What's new in this version (0.1.2)

- Initial release.
- Night mode sets the display idle timeout to 10 seconds and disables idle sleep.
- The display stays on while you work and turns off again after 10 seconds of inactivity.
- Press `Ctrl+Alt+N` for a 15-second temporary wake.
- Normal mode restores the original power plan.
- Lives in the notification-area overflow (drag it to the visible area if needed).

## Features (max 20)

- Night mode (10-second display timeout, idle sleep disabled)
- Display stays on while you work, turns off after 10 seconds of inactivity
- `Ctrl+Alt+N` temporary wake for 15 seconds
- Normal mode restores the original power plan
- Crash recovery
- Lives in the notification area
- Japanese/English tray labels
- No network communication
- No administrator privileges required

## Keywords (max 7)

night mode, display off, power plan, system tray, display, power saving, timer

## Category

Utilities & tools

## Subcategory

System utilities

## Age rating

3+ (Everyone)

## Privacy policy URL

https://github.com/tonbiattack/nightshift/blob/main/PRIVACY.md

## Support URL

https://github.com/tonbiattack/nightshift/issues

## Website

https://github.com/tonbiattack/nightshift

## Copyright

© 2026 Tonbiattack

## System requirements

- Windows 11 x64 (build 22000 or later)
- AC power recommended
- No administrator privileges required
- No .NET installation required (self-contained)

## Additional license terms

MIT License. https://github.com/tonbiattack/nightshift/blob/main/LICENSE

## Pricing

Free

## Markets

All markets (adjust as needed)

## Notes

- The Store version is the tray app only. The CLI is available in the GitHub Releases zip.
- Verified on Windows 11 Pro 10.0.26300 (Japanese locale), standard user, AC power, S3 standby.
- Not verified: Modern Standby (S0 low power idle), battery-powered behavior, lock screen / organizational policies / apps holding display requests, Windows on ARM, other OS languages.
