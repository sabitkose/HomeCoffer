# Local storage (SQLite) — design

Date: 2026-12-02 · Status: approved in conversation, pending written review

## Goal

Make the payment tracking screen persistent. Today all data lives in the in-memory `DemoBudget` and is lost when
the app closes. After this change, items, groups, period settings and realizations are stored in a local SQLite
database and survive restarts.

Out of scope: synchronization, encryption, item/group editing screens, the setup wizard, card payments and
asset/debt sections. Nothing user-visible changes except that realizations and undos are kept.

## Decisions

| Topic | Decision |
|---|---|
| Storage model | Current-state tables **plus** an append-only change log written in the same transaction. The log is write-only until sync exists; it prepares for the per-device change records described in the sync design. |
| Access | Hand-written SQL on `Microsoft.Data.Sqlite` (already a dependency, verified on all desktop OSes and Android in the spike). No ORM. |
| First run | If the database has no items, the fictional demo budget is written into it once, through the normal store operations. Removed when the setup wizard and item editing exist. To reset: delete the database file. |
| Location | The OS application data folder: `Environment.SpecialFolder.LocalApplicationData/HomeCoffer/homecoffer.db` (Linux `~/.local/share/HomeCoffer/`, Windows `%LOCALAPPDATA%\HomeCoffer\`, macOS `~/Library/Application Support/HomeCoffer/`). |
| Encryption at rest | None (not required by the spec; SQLCipher is incompatible with current SQLite). |

## Architecture

- `HomeCoffer.Domain` keeps all rules. One addition: a way to restore a `CellRecord` from storage with its frozen
  `PlannedAtRealization` (today the only factories recompute the plan from the item's current amount, which would be
  wrong after the plan changes). Proposed: `CellRecord.Restore(ItemId, Currency, BudgetMonth, Money? plannedAtRealization, IEnumerable<SubEntry>)`.
  A second, read-only addition lets storage save a schedule: `Schedule.StartMonth`, `Schedule.StartDate` and
  `Schedule.OneTimeDueDate`.
- `HomeCoffer.Data` gets:
  - `BudgetDatabase` — opens/creates the file (or an in-memory connection for tests), sets pragmas
    (`foreign_keys=ON`, `journal_mode=WAL` for files), runs schema migrations.
  - `BudgetStore` — the only API the app uses:
    - reads: `LoadPeriodSettings()`, `LoadItems()`, `LoadGroups()`, `LoadRecords(BudgetYear)`,
      `RecordOf(ItemId, BudgetMonth)`, `IsEmpty`;
    - writes: `SavePeriodSettings`, `AddGroup`, `AddItem`, `AddEntry(ItemId, BudgetMonth, Money, DateOnly)`
      (first entry realizes the cell and freezes the plan), `UndoRealization(ItemId, BudgetMonth)`.
    - Every write runs in one transaction: state tables change and one change-log row is appended, or nothing happens.
  - Serialization helpers for `Schedule`/`ScheduleEnd`, `Money` and dates, kept internal.
- `HomeCoffer.App`:
  - `DemoBudget` is replaced by a seeder, `DemoData.Seed(BudgetStore, today)`, which writes groups, items and past
    realizations through the store.
  - `PaymentTrackingViewModel` and `CellDetailsViewModel` depend on `BudgetStore` instead of `DemoBudget`; their
    behaviour is unchanged.
  - `MainWindow` opens the database at the default path, seeds it if empty, and builds the view model.

## Schema (version 1)

The groups table is `item_groups` because `GROUPS` is an SQL keyword in SQLite.

Schema version is kept in `PRAGMA user_version`. Migrations are an ordered list of SQL scripts; on open, every
script above the current version runs in one transaction and the version is bumped.

```
device        (id TEXT PK)                                   -- one row, random GUID made on first open
settings      (key TEXT PK, value TEXT NOT NULL)             -- month_start_day, year_start_month
item_groups   (id TEXT PK, name, kind, currency, parent_id NULL REFERENCES item_groups, sort_order INTEGER)
items         (id TEXT PK, name, kind, currency, planned_amount TEXT NULL, group_id NULL REFERENCES item_groups,
               sort_order INTEGER,
               frequency TEXT, start_month TEXT NULL, start_date TEXT NULL, due_day INTEGER NULL,
               due_date TEXT NULL, end_kind TEXT, end_date TEXT NULL, end_count INTEGER NULL)
cell_records  (item_id TEXT REFERENCES items, month TEXT, planned_at_realization TEXT NULL,
               PRIMARY KEY (item_id, month))
sub_entries   (id TEXT PK, item_id TEXT, month TEXT, amount TEXT, date TEXT, seq INTEGER,
               FOREIGN KEY (item_id, month) REFERENCES cell_records ON DELETE CASCADE)
change_log    (id TEXT PK, device_id TEXT, at_utc TEXT, kind TEXT, payload TEXT)   -- payload is JSON
```

Encoding rules:
- Ids: GUID strings. Enums: their names (`Income`, `Monthly`, `AfterOccurrences`).
- Amounts: decimal as invariant-culture text (no floating point); currency in its own column (the item's currency).
- Budget months: `YYYY-MM`. Dates: `YYYY-MM-DD`. Timestamps: ISO 8601 UTC.
- Sub-entries keep insertion order via `seq` and get a GUID so future sync can merge them without conflicts.
- `sort_order` preserves the order the grid shows groups and items in.

Change-log kinds in this change: `SettingsChanged`, `GroupAdded`, `ItemAdded`, `SubEntryAdded` (carries entry id,
item, month, amount, date, and the frozen plan when it realizes the cell), `RealizationUndone`. Timestamps come from
an injected `TimeProvider`.

## Error handling

- Opening a database whose `user_version` is newer than the app knows: fail with a clear exception rather than
  touching the data.
- Constraint violations or other SQLite errors inside a write roll back the transaction and propagate; the UI does
  not catch them in this change (no partial state is possible).
- Invalid stored values (unknown enum name, bad currency) surface as exceptions on load; no silent repair.

## Testing

New project `tests/HomeCoffer.Data.Tests` (xunit v3), using in-memory SQLite (shared-cache connection kept open
for the test's lifetime). Covers:
- round-trip of every schedule shape (one-time with/without due date, each month-based frequency with/without due
  day, weekly/biweekly) and every end rule; groups with parents; items with null planned amount;
- realizations keep their frozen plan after the item's plan changes; sub-entry order is preserved; undo removes the
  record and its sub-entries;
- every write appends exactly one change-log row with the device id and the expected kind/payload;
- a failing write leaves both state and log unchanged;
- migrations: fresh database ends at the latest version; a database from a newer version is refused;
- `IsEmpty` is true for a fresh database and false once an item exists (the seeder in the app relies on it; seeding itself is checked by running the app, since the app has no test project yet);
- the grid built from stored data equals the grid built from the same data in memory.

CI already builds and tests the whole solution on Linux, Windows and macOS; the new test project is added to
`HomeCoffer.slnx`.
