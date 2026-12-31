# HomeCoffer

HomeCoffer is a cross-platform desktop app for personal and family budgeting, income and expense tracking,
and asset management. Family members install it on their own computers and share the same data
through their own cloud folder (Dropbox, Google Drive, OneDrive, ...), end-to-end encrypted.
There is no server and no account.

## Screenshots

All figures are fictional sample data.

![Dashboard](docs/screenshots/dashboard.png)

| Payment tracking | Debts |
|---|---|
| ![Payment tracking](docs/screenshots/payment-tracking.png) | ![Debts](docs/screenshots/debts.png) |

![Net worth history](docs/screenshots/assets.png)

## Features

- **Payment tracking:** a 12-month grid of planned and actual income and expenses with recurring entries,
  groups, search (Ctrl+F), arrow-key navigation, drag-and-drop row ordering and Excel / PDF / CSV export.
- **Debts:** personal debts, loans and credit cards (statements, minimum and partial payments),
  with overdue and this month's lists.
- **Net worth history:** periodic snapshots of cash, bank, metals, crypto and receivables in multiple
  currencies, with online exchange rates, change history, CSV / Excel export and CSV import.
- **Dashboard:** net worth and convertible-to-cash totals, monthly change, goals with a pace forecast,
  a net worth history chart, "My assets" and debt summaries.
- **Sync:** share the family's data through a cloud folder you own (Ctrl+5), end-to-end encrypted with a
  family key and a printable recovery key; conflicting edits are detected, never silently overwritten.
- **Backup:** encrypted backup and restore.
- **Reminders:** runs in the system tray after its window is closed, can start with the computer, and sends
  native notifications for upcoming and overdue payments, snapshot reminders and reached goals.
- **Privacy on screen:** hide all amounts with one click (Ctrl+Shift+H).
- **Settings** (Ctrl+6): UI language (English and Turkish), region formats, light / dark / high contrast
  themes, a colour-blind palette, opening screen, budget periods and family members.
- A setup wizard for a new family or for joining one.

## Download

Prebuilt self-contained builds are attached to each
[GitHub release](https://github.com/sabitkose/HomeCoffer/releases):

- **Windows and macOS:** download the zip for your system, unzip it and run `HomeCoffer.Desktop`.
- **Linux:** download the AppImage, make it executable (`chmod +x HomeCoffer-x86_64.AppImage`) and run it,
  or use the zip.

The builds are not code-signed, so Windows SmartScreen and macOS Gatekeeper may ask for confirmation.

## Technology

- .NET 10, C#
- [Avalonia UI](https://avaloniaui.net/) for Windows, macOS and Linux
- SQLite for local storage; libsodium (via NSec) and .NET crypto for end-to-end encryption

Architecture rules:

1. The core (calculations, sync, encryption, data) is plain .NET and never references the UI.
2. OS-specific features (tray, notifications, autostart, secure key storage) sit behind interfaces with one implementation per OS.
3. UI strings live in resource files, never in code.

## Repository layout

| Path | Contents |
|---|---|
| `src/HomeCoffer.Domain` | Business rules and calculations. No I/O, no UI, no platform code. |
| `src/HomeCoffer.Data` | Local SQLite storage. |
| `src/HomeCoffer.Sync` | Change records, end-to-end encryption, cloud folder sync, conflicts. |
| `src/HomeCoffer.ExchangeRates` | Online snapshot rates: free keyless currency-api, with the ECB (Frankfurter) as fallback; requests carry only a date. |
| `src/HomeCoffer.Platform` | OS integration contracts (notifications, tray, autostart, key storage). |
| `src/HomeCoffer.Platform.{Linux,Windows,MacOS}` | Per-OS implementations of those contracts. |
| `src/HomeCoffer.App` | Avalonia UI: views, view models, localized strings (`Resources/Strings*.resx`). |
| `src/HomeCoffer.Desktop` | Desktop entry point. |
| `tests/` | Automated tests (xUnit v3, Microsoft Testing Platform). |
| `spike/` | Throwaway technology spike. See [spike/README.md](spike/README.md). |

Dependency direction: `Domain` ← `Data` ← `Sync` ← `App` ← `Desktop`; `Platform` contracts are
implemented per OS and wired up in `Desktop`.

## Building

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
dotnet build                                   # build everything
dotnet test                                    # run all tests
dotnet run --project src/HomeCoffer.Desktop    # start the desktop app
dotnet run --project src/HomeCoffer.Desktop -- --demo  # fill an empty database with sample data instead of the setup wizard
```

The spike has its own solution: see [spike/README.md](spike/README.md).

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE). Third-party components and their licenses are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
