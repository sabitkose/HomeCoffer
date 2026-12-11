# HomeCoffer

HomeCoffer is a cross-platform desktop app for personal and family budgeting, income and expense tracking,
and asset management. Family members install it on their own computers and share the same data
through their own cloud folder (Dropbox, Google Drive, OneDrive, ...), end-to-end encrypted.
There is no server and no account.

> **Status:** v1.0 is a local-only app: your data stays in a SQLite file on your computer.
> Cloud-folder sync with end-to-end encryption is in development; the net worth chart and goals
> are planned for v1.1.

## Screenshots

All figures are fictional sample data.

![Dashboard](docs/screenshots/dashboard.png)

| Payment tracking | Debts |
|---|---|
| ![Payment tracking](docs/screenshots/payment-tracking.png) | ![Debts](docs/screenshots/debts.png) |

![Net worth history](docs/screenshots/assets.png)

## Features

Available now:

- Payment tracking: a 12-month grid of planned and actual income and expenses, with recurring entries.
- Debts: personal debts, loans and credit cards (statements, minimum and partial payments).
- Asset history: periodic counts of cash, bank, metals, crypto and receivables in multiple currencies,
  with online exchange rates, change history, CSV / Excel export and CSV import.
- Dashboard with net worth, "My assets" and debt summaries.
- Setup wizard (or `--demo` sample data); localized UI (English and Turkish), regional formats follow the OS.

In development:

- Runs in the system tray after its window is closed and starts with the computer (can be switched off in Settings).
- Native notifications for upcoming and overdue payments, asset snapshot reminders and reached goals.
- Settings screen (Ctrl+6): UI language, region formats, opening screen, budget periods and family members.
- Multi-device sync through a user-owned cloud folder (Sync screen, Ctrl+5), end-to-end encrypted with a
  family key and a printable recovery key; conflicting edits are detected, never silently overwritten.

Planned (v1.1+):

- Net worth history chart and goals.

## Download

Prebuilt self-contained builds for Windows, macOS and Linux are attached to each
[GitHub release](https://github.com/sabitkose/HomeCoffer/releases). Unzip and run `HomeCoffer.Desktop`.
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
