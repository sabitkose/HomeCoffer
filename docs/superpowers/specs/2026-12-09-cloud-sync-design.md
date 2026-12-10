# Cloud sync (core) — Design

Lets several devices of one household share the same data through a folder that the user's cloud client (Google Drive,
Dropbox, OneDrive, rclone mount, ...) keeps in sync. The app never talks to a cloud API; it only reads and writes files in
that folder. Everything in the folder is end-to-end encrypted. This is the core only; see "Out of scope".

Vault design: `Teknik/Senkronizasyon ve Şifreleme.md`. Done in one branch (`cloud-sync`), implemented directly, no
sub-agents. The work is large, so the plan below is ordered so each step builds and tests on its own.

## Decisions

| Topic | Decision |
|---|---|
| Transport | A user-chosen local folder. Files are written only by their own device and never modified after writing. No cloud API, no OAuth. |
| Layout | See "Folder layout". Per-device, append-only, immutable encrypted chunks. |
| Crypto | `NSec` XChaCha20-Poly1305 with a random 256-bit **family key**. Each file is `version byte + 24-byte nonce + ciphertext`; the file's relative path is the authenticated associated data, so a file cannot be moved to another path unnoticed. |
| Recovery key | The family key, shown once as a Base32 string with a check digit, grouped for reading/printing. The user must confirm they saved it (re-type the last group) before sync is switched on. |
| Joining | A new device must have an **empty** database (no items, cards, debts, loans, assets, snapshots). It enters the recovery key, loads the newest snapshot and then applies all chunks. A device with data is refused ("export first, then join with a clean install"). No history merging. |
| Conflict | Per record: two devices changed the same record without seeing each other's change. Both values are kept; until a resolution screen exists the newer timestamp is shown. Adding new records or sub-entries is never a conflict. |
| Device-local state | Sync folder path, family key, "applied up to" positions and sync status live outside the synced data (see "Storage"). |

## Folder layout

```
HomeCoffer/
  family.json                          encrypted: format version, family id, creation time
  devices/<device-id>/<first>-<last>.log   encrypted chunk of change-log rows (seq first..last, zero-padded to 8 digits)
  snapshots/<device-id>-<yyyyMMddHHmmss>.snap   encrypted full state as of a per-device position map
```

- A chunk holds consecutive `change_log` rows of one device: `id`, `seq`, `at_utc`, `kind`, `payload`, `seen`.
- A device writes a chunk when it has unsent rows (after a write, debounced ~2 s, on start and on "Sync now"). It writes to a
  temp name inside its own folder and renames, so readers never see half a file. Chunk names never repeat for a device.
- A snapshot is written every 500 local rows since the last one, and on demand. It contains the whole database state
  (see "Snapshot format") plus the position map `device -> last seq included`. A joining device starts from the newest
  snapshot (by name) and applies chunks beyond that map. Old snapshots/chunks are never deleted in this version.
- The folder is watched (`FileSystemWatcher`) with a 30 s polling fallback, because cloud clients drop files late and some
  mounts raise no events. Unreadable/half-synced files are retried on the next pass; a file that fails authentication is
  reported once in the status and skipped, never applied.

## Change log additions

Schema version 9 (additions only):

- `change_log.seen TEXT NOT NULL DEFAULT '{}'`: JSON map `device-id -> last seq of that device applied here` at the moment
  the row was written (including the device's own previous seq).
- `entity_versions (entity TEXT PRIMARY KEY, device_id TEXT NOT NULL, seq INTEGER NOT NULL, at_utc TEXT NOT NULL, change_id TEXT NOT NULL)`:
  the last change that modified each record. `entity` is `"<table>:<id>"`.
- `conflicts (id TEXT PRIMARY KEY, entity TEXT NOT NULL, kept_change_id TEXT NOT NULL, other_change_id TEXT NOT NULL, detected_utc TEXT NOT NULL, resolved INTEGER NOT NULL DEFAULT 0)`.
- `sync_positions (device_id TEXT PRIMARY KEY, applied_seq INTEGER NOT NULL)`: how far each remote device's log has been applied.
  Applied changes from other devices are also inserted into `change_log` with their own `device_id`/`seq` (the unique index
  `(device_id, seq)` makes re-applying a no-op), so a device can later serve as a source for snapshots.

Local writes fill `seen` from `sync_positions` plus the own max seq, and update `entity_versions` in the same transaction as
today's `Write`.

## Applying remote changes

`ChangeApplier` (in `HomeCoffer.Data`, internal, no logging, no business-rule validation: the originating device already
validated) maps each of the ~44 change kinds to SQL that reads the payload. It does **not** share code with the local write
methods (the payloads already carry the full state, so splitting every method would touch ~3000 lines for little gain).
Instead a test replays every storage test's own log into an empty database and compares all tables, so any drift between a
local write and its replay fails a test. Changed kinds with a full payload are upserts (a change can bring back a record a
removal took away). `ChangeLog` (public) is the surface sync uses: `Read`, `Position`, `Apply`, `UnresolvedConflicts`.

For one remote row, in one transaction:

1. Skip it if `(device_id, seq)` is already in `change_log` (idempotent).
2. Rows are applied per device in `seq` order and in **causal order**: a row waits (`NotYet`) until every row its `seen` map names has been applied here; a missing seq waits too.
3. If the kind modifies or deletes an existing record (`*Changed`, `*Deleted`, `*Closed`, `*Reopened`, `SettingsChanged`,
   `StatementSet`, `LoanPrincipalSet` ...) look up `entity_versions[entity]`. It is a **conflict** when that version's
   `(device_id, seq)` is not covered by the incoming row's `seen` map and belongs to another device (the local side changed it
   without having seen the remote change, or the other way around).
4. No conflict: apply, update `entity_versions`.
   Conflict: record a `conflicts` row; the value with the newer `at_utc` (ties: larger device id) is the state; the other row
   stays in `change_log` and is referenced by the conflict. A removal (`*Deleted`, `*Undone`) that conflicts with a change loses to the change, whatever the
   timestamps; two removals do not conflict.
5. Insert the row into `change_log`, advance `sync_positions`.

Pure additions (`*Added`, `SubEntryAdded`, trades, payments, snapshots) just apply. Sub-entry and realization rows hang off
cell records; deleting a parent record whose children another device is still adding is the delete-vs-change case above.

The status line shows "N conflicts" (count of unresolved rows); the resolution screen is a later PR. Domain events after
applying remote rows make the open screens reload (same path the local writes use).

## Snapshot format

A snapshot is the encrypted JSON export of every synced table (all tables except `device`, `sync_positions`, `conflicts`
and `entity_versions` is rebuilt from it; `entity_versions` is restored from the same file so conflict detection continues
correctly) plus the position map. Loading is allowed only into an empty database, in one transaction. It is written by a
dedicated reader inside `HomeCoffer.Data` so it shares the schema knowledge.

## Storage (device-local)

A small `sync.json` next to the database (separate from the language file `device.json`) (`%LocalAppData%/HomeCoffer/`): sync folder path, enabled flag, last status.
The family key is stored with the OS secret store through `HomeCoffer.Platform` (Windows DPAPI, macOS Keychain, Linux
Secret Service) with an encrypted-file fallback protected by the user's own file permissions (0600) when no secret store is
available; the user is told when the fallback is used. Nothing here is synced, and none of it is written to `change_log`.

## Screens

- **Settings → Synchronization** (new section on the existing settings screen):
  - "Set up sync": choose folder → shows the new recovery key → confirm by re-typing the last group → starts. If the folder
    already holds a family, the screen offers "Join" instead (recovery key entry; refused when this database has data).
  - Status: last sync time, pending rows, "N conflicts", errors (wrong key, unreadable file, newer format).
  - "Sync now", "Turn off" (keeps local data, forgets the key and folder).
- Every message is localized (EN/TR) with the existing resource files.

## Out of scope (later PRs)

Pairing code/QR, removing a device and key rotation, the conflict resolution screen, attachments, device-to-member
assignment (the family list is synced per member: `FamilyMemberAdded`/`Changed`/`Deleted`; the older whole-list
`FamilyMembersChanged` rows are still applied), CSV import, encrypted backup, pruning old
chunks, Android/iOS.

## Plan (one branch, one PR)

1. Schema version 9 + `seen` filled on write + `entity_versions` maintained; tests.
2. Split local mutations into build-payload/apply-payload; `ChangeApplier` for all kinds; test per kind that replaying a
   device's own log into an empty database reproduces the same state (the central invariant).
3. Crypto (`HomeCoffer.Sync`): key generation, recovery key encode/decode with check digit, file seal/open, path binding; tests.
4. Chunk writer/reader and snapshot writer/loader over an abstract folder (`ISyncFolder`, with in-memory and real
   implementations); tests with two simulated devices: converge, concurrent edit conflict, concurrent adds, repeated apply,
   missing seq, tampered file, join with data refused.
5. Sync service (watcher + polling + debounce, status) in `HomeCoffer.Sync`, key storage in `HomeCoffer.Platform*`.
6. Settings screen section, localization, status display; manual two-folder run.
7. README/vault updates, handover note.

## Known limits (documented, accepted)

- A removed/lost device cannot be revoked yet (no key rotation).
- A conflict is shown as the newer value until the resolution screen exists.
- Old chunks accumulate; a joining device starts from the newest snapshot so join time stays bounded.
- Clocks that differ a lot between devices can pick the "wrong" displayed value of a conflict; no value is lost.
