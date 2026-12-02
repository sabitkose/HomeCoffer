# Item adding and editing — design

Date: 2026-12-02 · Status: approved in conversation, pending written review

## Goal

Let users define their own budget. Today the payment tracking grid only shows the fictional demo items; there is
no way to add, change, end or delete an item. After this change, items are added from the grid, edited from their
row header, and a new group can be created while editing an item.

Out of scope: undo/redo (Ctrl+Z), the item history tab, renaming or deleting groups, the linked asset field (no
assets exist yet), drag-and-drop row ordering, card payment and asset/debt sections, the setup wizard.

## Decisions

| Topic | Decision |
|---|---|
| Where the editor lives | An overlay dialog on the payment tracking screen, like the cell details dialog. No separate window. |
| Opening | "+ Add item" on the INCOME and EXPENSE section headings (kind preset from the section). Clicking an item's row header, or Enter on it, opens the same dialog in edit mode. Clicking a group heading keeps collapsing/expanding it. |
| Kind and currency lock | If the item has at least one realized cell, kind and currency are read-only, with the hint "It has realized entries, so this cannot be changed. End the item and add a new one if needed." Otherwise both are editable. |
| Currency list | Every ISO 4217 currency, searchable by code or name. Currencies already used by items come first. A new item defaults to the currency most used by existing items (replaced by the main currency setting once the setup wizard exists). |
| Groups | The group list shows only groups with the item's kind and currency, plus "No group" and "+ New group…". |
| New group | "+ New group…" reveals a name field and an optional parent group (compatible groups only). The group takes the item's kind and currency. It is created only when the item is saved; cancelling the dialog creates nothing. A sibling with the same name (same parent, case-insensitive) is refused. |
| Planned amount | Optional for every frequency. Without one, the item produces no planned cells; unplanned entries can still be recorded. |
| Delete | Only an item with no realized cell can be deleted, after a confirmation inside the dialog. Otherwise the dialog shows "It has realized entries, so it cannot be deleted, only ended." Ending = setting an end in the End field. |
| New item position | Last in its section, or last in its group. An item moved to another group goes last in that group. |
| Hidden after save | If the saved item has nothing to show in the selected year (no plan this year, no entries) and "Show all" is off, the screen shows a short notice: "Saved. It has nothing in this year, so it is hidden; turn on Show all to see it." |

## Fields by frequency

| Frequency | Start | Due | End |
|---|---|---|---|
| Monthly, every 2/3/6 months, yearly | month and year | none, or day of month (1–31) | never, on a date, after N occurrences |
| Weekly, biweekly | date | (no field: each occurrence is due on its own date) | never, on a date, after N occurrences |
| One-time | month and year | none, or a date inside that budget month | (no field) |

Name is required (trimmed, not blank). Amounts must be positive when given. N ≥ 1. Day 1–31.

Validation errors appear under the field; Save is disabled until the form is valid.

## Architecture

### Domain (`HomeCoffer.Domain`)

- `ItemDraft` — the form's values as entered (name, kind, currency, group, frequency, planned amount, start month
  or date, due kind and value, end kind and value). `ItemDraft.FromItem(Item, PeriodCalendar)` fills it for
  editing; `Validate(PeriodCalendar)` returns per-field errors (as codes the app turns into localized text);
  `ToItem(ItemId, PeriodCalendar)` builds the `Item` when valid. All frequency-dependent rules above live here.
- `ItemRules` — pure checks used by both the dialog and storage:
  - `CanDelete(bool hasRealizedCells)`;
  - `KindAndCurrencyLocked(bool hasRealizedCells)`;
  - `CompatibleGroups(ItemKind, Currency, IEnumerable<Group>)`;
  - `IsGroupNameTaken(string name, GroupId? parent, IEnumerable<Group>)`.

### Data (`HomeCoffer.Data`)

No schema change; no new migration.

- `HasRealizedCells(ItemId)`.
- `UpdateItem(Item)` — updates every column, appends `ItemChanged` with the full item (same payload shape as
  `ItemAdded`). Moving to another group sets `sort_order` to the end. Throws and writes nothing if: the item does
  not exist; kind or currency changed while realized cells exist; the group's kind or currency differ from the item's.
- `DeleteItem(ItemId)` — deletes the row, appends `ItemDeleted` with the id. Throws and writes nothing if realized
  cells exist. Planned cells are computed from the schedule, so nothing else is stored for the item.
- `AddItem` also gets the group compatibility check.
- `AddGroup` (exists) — also refuses a duplicate sibling name and a parent with a different kind or currency.

New group then item are two writes in order. If the second fails, an empty group remains; empty groups are not
shown, so this is harmless.

### App (`HomeCoffer.App`)

- `ItemEditorViewModel` — holds an `ItemDraft`, exposes fields and their errors, the visible fields per frequency,
  the currency and group lists, lock and delete state, and Save / Delete / Cancel commands. On save it writes
  through `BudgetStore` and asks the screen to rebuild.
- `PaymentTrackingViewModel` gets `Editor` (like `Details`), `AddItem(ItemKind)`, `EditItem(ItemId)` and the
  hidden-after-save notice.
- `PaymentTrackingView.axaml` gets the add buttons, the clickable row header and the editor overlay. Esc closes it.
- New strings in `Strings.resx` and `Strings.tr.resx`.
- Currency names come from .NET's `RegionInfo` data (no new dependency).

## Testing

- Domain: `ItemDraft` round trip (`FromItem` → `ToItem`) for every frequency; each validation error; due date
  outside a one-time month; `ItemRules` checks.
- Data: update changes what `LoadItem` returns and appends one `ItemChanged`; locked kind/currency refused;
  incompatible group refused; move to group goes last; delete removes the item and appends `ItemDeleted`; delete with
  realized cells refused; duplicate group name refused. Every refusal leaves state and log unchanged.
- App: tried by hand — add, edit, change amount (realized cells keep their plan), end, delete, new group, hidden
  notice, Turkish and English text.
