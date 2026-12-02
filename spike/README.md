# Technology spike

Throwaway code that answers one question before real development starts: does .NET + Avalonia
cover everything the design needs on Windows, macOS and Linux? Nothing here is production code;
it will be deleted once the results are recorded.

## Projects

| Project | Purpose |
|---|---|
| `HomeCoffer.Spike.Core` | UI-free checks: AES-GCM, ChaCha20, ECDH, HKDF (OS crypto); XChaCha20, X25519, Ed25519, Argon2id (libsodium via NSec); SQLite version, WAL, JSON, bulk writes. |
| `HomeCoffer.Spike.Probe` | Console runner for the core checks. Exit code 0 when all pass. Runs on CI for all three OSes. |
| `HomeCoffer.Spike.Ui` | Views shared by desktop and mobile: payment grid, ScottPlot chart, core checks, sample data. |
| `HomeCoffer.Spike.Desktop` | Desktop app: the shared views plus the OxyPlot comparison and platform integration (tray, notifications, autostart). |
| `HomeCoffer.Spike.Mobile` | Mobile shell: the shared views in tabs, padded to the device safe area. |
| `HomeCoffer.Spike.Mobile.Android` / `.iOS` | Mobile heads. Not in the solution file because they need the .NET `android` / `ios` workloads; built by the `spike-mobile` CI workflow, which also publishes an installable APK. |

## Checklist

Run `dotnet run --project src/HomeCoffer.Spike.Desktop` on each OS and fill in the table.

| # | Question | How to test | Linux | Windows | macOS |
|---|---|---|---|---|---|
| 1 | Tray icon, close-to-tray | Close the window; the app stays in the tray; the tray menu shows or quits it. | ✅ KDE | | |
| 2 | Native notifications | *Platform* tab: send now, send in 10 s with the window closed. | ✅ KDE | | |
| 3 | Autostart | *Platform* tab: enable, log out and in; the app starts in the tray. | | | |
| 4 | Large grid | *Payment grid*: load 600, 2,000 and 10,000 rows; scroll, edit, sort. Note load time and smoothness. | ✅ | | |
| 5 | Grid keyboard | Arrows, Tab, Enter, F2, Esc, Home/End, PageUp/PageDown without a mouse. | | | |
| 6 | Charts | **Decision: ScottPlot** (preferred over OxyPlot in the Linux test). Both chart tabs: line patterns, stacked area, log scale, dashed target, hide amounts, hover, keyboard (ScottPlot tab: click the chart, then Left/Right). | ✅ | | |
| 7 | Screen reader | Orca (Linux), Narrator/NVDA (Windows), VoiceOver (macOS): tabs, buttons, grid cells and chart names are read. | | | |
| 8 | Crypto and SQLite | *Core checks* tab, or CI (`spike-probe` workflow). | ✅ | ✅ CI (Windows 11 x64) | ✅ CI (macOS 26 arm64) |
| 9 | Mobile | Build: `spike-mobile` CI workflow. Run: install the APK from the workflow artifacts on an Android phone and tap *Run core checks*. iOS needs a Mac (simulator) or an Apple developer account (device). | Android ✅ (Galaxy S23 Ultra): 13/13 checks; tabs, grid (scroll, edit) and chart (pan) work by touch | – | iOS ✅ builds and links for device (unsigned CI build); not run on a device |
| 10 | Licenses | All dependencies MIT-compatible. See `THIRD-PARTY-NOTICES.md`. | ✅ | ✅ | ✅ |

## Findings so far

- **Licensing:** TreeDataGrid 12.x requires a commercial license, so the grid uses the MIT DataGrid.
- **Notifications:** DesktopNotifications.FreeDesktop pulls a vulnerable Tmds.DBus; Linux notifications use Tmds.DBus.Protocol directly. There is no maintained cross-platform package for macOS; the spike uses an `osascript` fallback, and the product needs `UNUserNotificationCenter` from a signed app bundle.
- **Charts:** LiveCharts2 is not built for Avalonia 12 yet. ScottPlot and OxyPlot were compared side by side; **ScottPlot was chosen** for its look and interaction. ScottPlot has no native log axis, so the log scale is done with log-transformed data and custom tick labels (works in the spike).
- **Mobile crypto:** libsodium ships native builds for Android and iOS devices but not for the iOS simulator, so an iOS simulator build fails to link. CI builds for iOS devices without signing instead. The product needs a simulator-capable crypto option or device-only iOS testing.
- **Android edge to edge:** Avalonia 12 draws under the status bar and camera cutout; mobile views must apply `InsetsManager.SafeAreaPadding`.
- **Linux accessibility:** Avalonia 12 ships an AT-SPI backend (`Avalonia.FreeDesktop.AtSpi`).
- **Crypto and SQLite:** all 13 checks pass on Linux x64, Windows 11 x64 and macOS 26 arm64; 50,000 change records insert in about 0.6 s; Argon2id (64 MiB, 3 passes) takes about 130 ms.
- **Charts render off the UI thread:** ScottPlot draws on Avalonia's render thread, so label
  formatters and other chart callbacks must not read UI controls (doing so throws and leaves the chart
  blank). Capture plain values when building the plot. Headless rendering runs on the UI thread and
  does not reveal this, so chart checks must also run in the real desktop app.
- **Payment grid:** 10,000 rows scroll and navigate smoothly on Linux (KDE, Wayland). Tray and D-Bus notifications work on KDE.
