# HomeCoffer

HomeCoffer is a cross-platform desktop app for personal and family budgeting, income and expense tracking,
and asset management. Family members install it on their own computers and share the same data
through their own cloud folder (Dropbox, Google Drive, OneDrive, ...), end-to-end encrypted.
There is no server and no account.

> **Status:** pre-alpha. The design is complete; the repository currently contains only a
> technology spike (`spike/`) that validates the stack on Windows, macOS and Linux.

## Planned features

- Payment tracking: a 12-month grid of planned and actual income and expenses, with recurring entries.
- Debts and credit cards, including minimum and partial payments.
- Asset history: periodic counts of cash, investments, valuables and receivables, in multiple currencies.
- Dashboard with net worth history, goals and native reminders.
- Multi-device sync through a user-owned cloud folder, end-to-end encrypted, no data overwritten on conflicts.
- Localized UI (English and Turkish first); regional formats follow the OS.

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
| `spike/` | Throwaway technology spike. See [spike/README.md](spike/README.md). |

## Building

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
cd spike
dotnet run --project src/HomeCoffer.Spike.Probe     # headless crypto and SQLite checks
dotnet run --project src/HomeCoffer.Spike.Desktop   # desktop spike app
```

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE). Third-party components and their licenses are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
